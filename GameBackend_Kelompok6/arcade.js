const { createHash, randomBytes, randomUUID, scrypt, timingSafeEqual } = require('node:crypto');
const derive = require('node:util').promisify(scrypt);
const digest = value => createHash('sha256').update(value).digest('hex');
const secret = () => randomBytes(24).toString('hex');
const secretFormat = /^[a-f0-9]{48}$/;
const matchLifetime = 30 * 60 * 1000;
const results = '(SELECT host_id AS userId, host_score AS score FROM arcade_matches WHERE winner_id IS NOT NULL ' +
  'UNION ALL SELECT guest_id AS userId, guest_score AS score FROM arcade_matches WHERE winner_id IS NOT NULL)';
const coopResults = "(SELECT host_id AS userId, host_score AS score FROM arcade_matches WHERE mode = 'coop' AND team_won IS NOT NULL AND host_score IS NOT NULL AND guest_score IS NOT NULL " +
  "UNION ALL SELECT guest_id AS userId, guest_score AS score FROM arcade_matches WHERE mode = 'coop' AND team_won IS NOT NULL AND host_score IS NOT NULL AND guest_score IS NOT NULL)";
const validScore = score => Number.isSafeInteger(score) && score >= 0 && score <= 1_000_000;

const run = (db, sql, params = []) => new Promise((resolve, reject) =>
  db.run(sql, params, function (error) { error ? reject(error) : resolve(this); }));
const get = (db, sql, params) => new Promise((resolve, reject) =>
  db.get(sql, params, (error, row) => error ? reject(error) : resolve(row)));
const all = (db, sql) => new Promise((resolve, reject) =>
  db.all(sql, (error, rows) => error ? reject(error) : resolve(rows)));

function credentials(body) {
  const username = typeof body?.username === 'string' ? body.username.trim().toLowerCase() : '';
  const password = body?.password;
  return /^[a-z0-9_-]{3,24}$/.test(username) && typeof password === 'string' &&
    password.length >= 8 && password.length <= 128 ? { username, password } : null;
}

module.exports = function mountArcade(app, getDb) {
  const sessions = new Map();
  const tickets = new Map();
  let migration;
  async function database() {
    const db = getDb();
    migration ??= (async () => {
      await run(db, 'CREATE TABLE IF NOT EXISTS arcade_matches (' +
        'id TEXT PRIMARY KEY, host_id INTEGER NOT NULL REFERENCES users(id), host_session TEXT NOT NULL, ' +
        'guest_id INTEGER REFERENCES users(id), created_at INTEGER NOT NULL, host_score INTEGER, ' +
        "guest_score INTEGER, winner_id INTEGER REFERENCES users(id), mode TEXT NOT NULL DEFAULT 'pvp', " +
        'team_score INTEGER, team_won INTEGER)');
      const columns = new Set((await all(db, 'PRAGMA table_info(arcade_matches)')).map(column => column.name));
      for (const [column, declaration] of [
        ['mode', "TEXT NOT NULL DEFAULT 'pvp'"], ['team_score', 'INTEGER'], ['team_won', 'INTEGER'],
      ]) {
        if (columns.has(column)) continue;
        try { await run(db, 'ALTER TABLE arcade_matches ADD COLUMN ' + column + ' ' + declaration); }
        catch (failure) {
          if (!/^SQLITE_ERROR: duplicate column name: /.test(failure.message)) throw failure;
        }
      }
    })().catch(error => { migration = undefined; throw error; });
    await migration;
    return db;
  }

  const error = (res, status, message) => res.status(status).json({ status: 'error', message });
  const route = handler => async (req, res) => {
    try { await handler(req, res); }
    catch (failure) {
      console.error('[ARCADE]', failure.code || failure.name);
      error(res, 500, 'Database unavailable. Try again.');
    }
  };
  function issue(entries, data, lifetime) {
    const token = secret();
    const now = Date.now();
    for (const [key, entry] of entries) if (entry.expires <= now) entries.delete(key);
    entries.set(digest(token), { ...data, expires: now + lifetime });
    return token;
  }
  function signin(res, userId, username, status = 200) {
    const token = issue(sessions, { userId, username }, 8 * 60 * 60 * 1000);
    res.status(status).json({ status: 'success', userId, username, token });
  }
  const auth = handler => route(async (req, res) => {
    const token = req.get('authorization')?.match(/^Bearer ([a-f0-9]{48})$/)?.[1];
    const key = token && digest(token);
    const account = sessions.get(key);
    if (!account || account.expires <= Date.now()) {
      sessions.delete(key);
      return error(res, 401, 'Session expired. Log in again.');
    }
    await handler(req, res, account, key);
  });

  app.post('/api/register', route(async (req, res) => {
    const input = credentials(req.body);
    if (!input) return error(res, 400, 'Username: 3–24 letters, numbers, _ or -. Password: 8–128 characters.');
    const salt = randomBytes(16).toString('hex');
    const hash = await derive(input.password, salt, 64);
    try {
      const row = await run(await database(), 'INSERT INTO users (username, password_hash) VALUES (?, ?)',
        [input.username, salt + ':' + hash.toString('hex')]);
      signin(res, row.lastID, input.username, 201);
    } catch (failure) {
      if (failure.code === 'SQLITE_CONSTRAINT') return error(res, 409, 'Username already exists.');
      throw failure;
    }
  }));

  app.post('/api/login', route(async (req, res) => {
    const input = credentials(req.body);
    if (!input) return error(res, 400, 'Enter a valid username and password.');
    const user = await get(await database(), 'SELECT id, username, password_hash FROM users WHERE username = ?', [input.username]);
    const stored = user?.password_hash?.split(':');
    const valid = stored?.length === 2 && /^[a-f0-9]{32}$/.test(stored[0]) && /^[a-f0-9]{128}$/.test(stored[1]);
    const attempt = await derive(input.password, valid ? stored[0] : '00000000000000000000000000000000', 64);
    if (!valid || !timingSafeEqual(Buffer.from(stored[1], 'hex'), attempt)) {
      return error(res, 401, 'Incorrect username or password.');
    }
    signin(res, user.id, user.username);
  }));
  app.post('/api/logout', auth((req, res, account, key) => {
    sessions.delete(key);
    res.json({ status: 'success' });
  }));
  app.get('/api/session', auth((req, res, account) => {
    res.json({ status: 'success', userId: account.userId, username: account.username });
  }));
  app.post('/api/matches', auth(async (req, res, account, key) => {
    const mode = req.body?.mode ?? 'pvp';
    if (mode !== 'pvp' && mode !== 'coop') return error(res, 400, 'Invalid match mode.');
    const matchId = randomUUID();
    await run(await database(), 'INSERT INTO arcade_matches (id, host_id, host_session, created_at, mode) VALUES (?, ?, ?, ?, ?)',
      [matchId, account.userId, key, Date.now(), mode]);
    res.status(201).json({ status: 'success', matchId });
  }));
  app.post('/api/matches/ticket', auth((req, res, account, key) => {
    res.json({ status: 'success', ticket: issue(tickets, { key }, 30_000) });
  }));
  app.post('/api/matches/:id/join', auth(async (req, res, host, key) => {
    const token = req.body?.ticket;
    const ticketKey = typeof token === 'string' && secretFormat.test(token) ? digest(token) : null;
    const ticket = tickets.get(ticketKey);
    const guest = sessions.get(ticket?.key);
    const now = Date.now();
    if (!ticket || ticket.expires <= now || !guest || guest.expires <= now)
      return error(res, 403, 'Join ticket expired. Try joining again.');
    if (host.userId === guest.userId) return error(res, 409, 'Join with a different account.');
    tickets.delete(ticketKey);
    const row = await run(await database(), 'UPDATE arcade_matches SET guest_id = ? ' +
      'WHERE id = ? AND host_id = ? AND host_session = ? AND created_at > ? AND guest_id IS NULL AND winner_id IS NULL AND team_won IS NULL',
      [guest.userId, req.params.id, host.userId, key, now - matchLifetime]);
    if (!row.changes) return error(res, 409, 'Match unavailable.');
    res.json({ status: 'success', userId: guest.userId, username: guest.username });
  }));
  app.post('/api/matches/:id/result', auth(async (req, res, host, key) => {
    const { hostScore, guestScore, winnerId } = req.body ?? {};
    if (!validScore(hostScore) || !validScore(guestScore) || !Number.isSafeInteger(winnerId))
      return error(res, 400, 'Invalid match result.');
    const db = await database();
    await run(db, 'UPDATE arcade_matches SET host_score = ?, guest_score = ?, winner_id = ? ' +
      'WHERE id = ? AND host_id = ? AND host_session = ? AND created_at > ? ' +
      "AND mode = 'pvp' AND guest_id IS NOT NULL AND winner_id IS NULL AND ? IN (host_id, guest_id)",
      [hostScore, guestScore, winnerId, req.params.id, host.userId, key, Date.now() - matchLifetime, winnerId]);
    const row = await get(db, 'SELECT host_score, guest_score, winner_id FROM arcade_matches ' +
      "WHERE id = ? AND host_id = ? AND host_session = ? AND mode = 'pvp'", [req.params.id, host.userId, key]);
    if (row?.host_score !== hostScore || row.guest_score !== guestScore || row.winner_id !== winnerId)
      return error(res, 409, 'Match unavailable or a different result is already final.');
    res.json({ status: 'success' });
  }));
  app.post('/api/matches/:id/coop-result', auth(async (req, res, host, key) => {
    const { hostScore, guestScore, won } = req.body ?? {};
    if (!validScore(hostScore) || !validScore(guestScore) || typeof won !== 'boolean') return error(res, 400, 'Invalid co-op result.');
    const db = await database();
    await run(db, 'UPDATE arcade_matches SET host_score = ?, guest_score = ?, team_score = ?, team_won = ? ' +
      "WHERE id = ? AND host_id = ? AND host_session = ? AND mode = 'coop' AND created_at > ? " +
      'AND guest_id IS NOT NULL AND team_won IS NULL',
      [hostScore, guestScore, hostScore + guestScore, Number(won), req.params.id, host.userId, key, Date.now() - matchLifetime]);
    const row = await get(db, 'SELECT host_score, guest_score, team_won FROM arcade_matches ' +
      "WHERE id = ? AND host_id = ? AND host_session = ? AND mode = 'coop'", [req.params.id, host.userId, key]);
    if (row?.host_score !== hostScore || row.guest_score !== guestScore || row.team_won !== Number(won))
      return error(res, 409, 'Co-op match unavailable or a different result is already final.');
    res.json({ status: 'success' });
  }));

  const highScore = table => auth(async (req, res, account) => {
    const row = await get(await database(), 'SELECT MAX(score) AS highScore FROM ' + table + ' WHERE userId = ?', [account.userId]);
    res.json({ status: 'success', highScore: row.highScore ?? 0 });
  });
  const leaderboard = table => route(async (req, res) => {
    const data = await all(await database(), 'SELECT u.id AS userId, u.username, MAX(r.score) AS score FROM ' + table +
      ' r JOIN users u ON u.id = r.userId GROUP BY u.id, u.username ORDER BY score DESC, u.username COLLATE NOCASE, u.id LIMIT 10');
    res.json({ status: 'success', data });
  });
  app.get('/api/pvp/highscore', highScore(results));
  app.get('/api/leaderboard', leaderboard(results));
  app.get('/api/coop/highscore', highScore(coopResults));
  app.get('/api/coop/leaderboard', leaderboard(coopResults));
};
