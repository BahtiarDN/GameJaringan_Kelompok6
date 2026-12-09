const assert = require('node:assert/strict');
const { spawn } = require('node:child_process');
const { once } = require('node:events');
const fs = require('node:fs/promises');
const path = require('node:path');
const os = require('node:os');
const { test } = require('node:test');
const sqlite3 = require('sqlite3');

test('legacy storage, account admission, immutable results and unique PvP ranking', async t => {
  const folder = await fs.mkdtemp(path.join(os.tmpdir(), 'plane-arcade-test-'));
  const file = path.join(folder, 'legacy.db');
  const legacy = new sqlite3.Database(file);
  await new Promise((resolve, reject) => legacy.exec(
    'CREATE TABLE scores (id INTEGER PRIMARY KEY, user_id INTEGER NOT NULL, score INTEGER NOT NULL, played_at DATETIME DEFAULT CURRENT_TIMESTAMP);' +
    'INSERT INTO scores (user_id, score) VALUES (1, 999);' +
    'CREATE TABLE arcade_matches (id TEXT PRIMARY KEY, host_id INTEGER NOT NULL, host_session TEXT NOT NULL, ' +
    'guest_id INTEGER, created_at INTEGER NOT NULL, host_score INTEGER, guest_score INTEGER, winner_id INTEGER);' +
    "INSERT INTO arcade_matches VALUES ('old-pvp',1,'legacy',2,0,18,12,1);",
    error => error ? reject(error) : resolve()));
  await new Promise(resolve => legacy.close(resolve));
  const proc = spawn(process.execPath, ['server.js'], {
    env: { ...process.env, PORT: '0', ARCADE_DB: file, ARCADE_DEMO: '0', BIND_ADDRESS: '127.0.0.1' },
    stdio: ['ignore', 'pipe', 'inherit'],
  });
  t.after(async () => {
    if (proc.exitCode == null && proc.signalCode == null) {
      const exited = once(proc, 'exit');
      proc.kill();
      await exited;
    }
    await fs.rm(folder, { recursive: true });
  });
  let log = '';
  const base = await new Promise((resolve, reject) => {
    const timeout = setTimeout(() => reject(new Error('Backend did not start')), 5000);
    proc.stdout.on('data', chunk => {
      log += chunk;
      const url = log.match(/URL: (http:\/\/127\.0\.0\.1:\d+)/)?.[1];
      if (url) { clearTimeout(timeout); resolve(url); }
    });
    proc.once('error', reject);
  });

  async function request(route, body, token, status = 200) {
    const response = await fetch(base + '/api/' + route, {
      method: body === undefined ? 'GET' : 'POST',
      headers: { 'Content-Type': 'application/json', ...(token && { Authorization: 'Bearer ' + token }) },
      body: body === undefined ? undefined : JSON.stringify(body),
      signal: AbortSignal.timeout(3000),
    });
    const data = await response.json();
    assert.equal(response.status, status, route + ': ' + data.message);
    return data;
  }

  const password = 'test-only-arcade';
  const login = username => ({ username, password });
  await request('health');
  await request('login', login('unknown'), null, 401);
  const host = await request('register', login('falcon'), null, 201);
  const guest = await request('register', login('kite'), null, 201);
  await request('register', login('FALCON'), null, 409);
  const secondSession = await request('login', login('falcon'));
  assert.equal(secondSession.userId, host.userId);
  await request('login', { username: 'falcon', password: 'incorrect11' }, null, 401);
  assert.equal((await request('score/highscore/1')).highScore, 999);
  assert.equal((await request('pvp/highscore', undefined, host.token)).highScore, 18);

  async function match(visitor, hostScore, guestScore) {
    const { matchId } = await request('matches', {}, host.token, 201);
    const route = 'matches/' + matchId;
    const { ticket } = await request('matches/ticket', {}, visitor.token);
    await request(route + '/join', { ticket }, secondSession.token, 409);
    // Each approval consumes its ticket, including failed admission.
    const fresh = await request('matches/ticket', {}, visitor.token);
    assert.equal((await request(route + '/join', { ticket: fresh.ticket }, host.token)).userId, visitor.userId);
    await request(route + '/join', { ticket: fresh.ticket }, host.token, 403);
    const result = { hostScore, guestScore, winnerId: host.userId };
    await request(route + '/result', result, visitor.token, 409);
    await Promise.all([request(route + '/result', result, host.token), request(route + '/result', result, host.token)]);
    await request(route + '/result', { ...result, guestScore: guestScore + 1 }, host.token, 409);
  }

  await match(guest, 100, 70);
  await match(guest, 20, 10);
  assert.equal((await request('pvp/highscore', undefined, host.token)).highScore, 100);
  assert.equal((await request('pvp/highscore', undefined, guest.token)).highScore, 70);
  const two = await request('leaderboard');
  assert.deepEqual(two.data.map(row => [row.username, row.score]), [['falcon', 100], ['kite', 70]]);
  for (let i = 0; i < 10; i++) {
    const visitor = await request('register', login('wing' + i), null, 201);
    await match(visitor, 5, 40);
  }
  const top = (await request('leaderboard')).data;
  assert.equal(top.length, 10);
  assert.equal(new Set(top.map(row => row.userId)).size, 10);
  assert.deepEqual(top.slice(2).map(row => row.username), Array.from({ length: 8 }, (_, index) => 'wing' + index));
  const emptyCoop = await request('coop/leaderboard');
  assert.deepEqual(emptyCoop.data, []);
  const numeric = { username: 'numeric_guest', password: '11111111' };
  const numericGuest = await request('register', numeric, null, 201);
  assert.equal((await request('login', numeric)).userId, numericGuest.userId);
  await request('login', { ...numeric, password: '11111112' }, null, 401);
  const incomplete = await request('matches', { mode: 'coop' }, host.token, 201);
  await request('matches/' + incomplete.matchId + '/coop-result', { hostScore: 80, guestScore: 60, won: true }, host.token, 409);

  async function coop(partner, teamScore, won) {
    const { matchId } = await request('matches', { mode: 'coop' }, host.token, 201);
    const route = 'matches/' + matchId;
    const { ticket } = await request('matches/ticket', {}, partner.token);
    await request(route + '/join', { ticket }, host.token);
    await request(route + '/result', { hostScore: 80, guestScore: 0, winnerId: host.userId }, host.token, 409);
    const result = { hostScore: teamScore, guestScore: teamScore === 80 ? 60 : teamScore, won };
    await request(route + '/coop-result', result, partner.token, 409);
    await request(route + '/coop-result', result, secondSession.token, 409);
    await Promise.all([request(route + '/coop-result', result, host.token), request(route + '/coop-result', result, host.token)]);
    await request(route + '/coop-result', { ...result, won: !won }, host.token, 409);
  }

  await coop(numericGuest, 80, true);
  await coop(numericGuest, 25, false);
  assert.equal((await request('coop/highscore', undefined, host.token)).highScore, 80);
  assert.equal((await request('coop/highscore', undefined, numericGuest.token)).highScore, 60);
  assert.equal((await request('pvp/highscore', undefined, host.token)).highScore, 100);
  for (let i = 0; i < 10; i++) {
    const visitor = await request('login', login('wing' + i));
    await coop(visitor, 40, false);
  }
  const coopTop = (await request('coop/leaderboard')).data;
  assert.equal(coopTop.length, 10);
  assert.equal(new Set(coopTop.map(row => row.userId)).size, 10);
  assert.deepEqual(coopTop.slice(0, 2).map(row => [row.username, row.score]), [['falcon', 80], ['numeric_guest', 60]]);
  assert.deepEqual(coopTop.slice(2).map(row => row.username), Array.from({ length: 8 }, (_, index) => 'wing' + index));
  await request('logout', {}, host.token);
  await request('pvp/highscore', undefined, host.token, 401);
});
