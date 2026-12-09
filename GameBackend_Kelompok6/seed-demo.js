// Run against the dedicated local demo backend with ARCADE_DEMO=1.
const assert = require('node:assert/strict');
const base = process.env.ARCADE_API_URL || 'http://127.0.0.1:5000';
const players = ['paper_falcon', 'paper_kite', 'paper_osprey', 'paper_swift'];
const password = '11111111';

async function call(path, data, token, expected = 200) {
  const response = await fetch(base + '/api/' + path, {
    method: data === undefined ? 'GET' : 'POST',
    headers: { 'Content-Type': 'application/json', ...(token && { Authorization: 'Bearer ' + token }) },
    body: data === undefined ? undefined : JSON.stringify(data),
    signal: AbortSignal.timeout(6000),
  });
  const result = await response.json();
  assert.equal(response.status, expected, result.message || path);
  return result;
}

async function seed() {
  const health = await call('health');
  assert.equal(health.demo, true, 'Seed requires the demo backend (ARCADE_DEMO=1).');
  const accounts = {};
  for (const username of players) {
    const credentials = { username, password };
    try { accounts[username] = await call('register', credentials, null, 201); }
    catch (error) {
      if (error.actual !== 409) throw error;
      accounts[username] = await call('login', credentials);
    }
  }
  // Read each authenticated account's best so the seed still works if it falls off the Top 10.
  const best = {};
  for (const username of players) {
    best[username] = (await call('coop/highscore', undefined, accounts[username].token)).highScore;
  }
  let added = 0;
  for (const [a, b, teamScore, won] of [
    ['paper_falcon', 'paper_kite', 80, true],
    ['paper_falcon', 'paper_osprey', 50, false],
    ['paper_swift', 'paper_osprey', 20, false],
  ]) {
    if (best[a] >= teamScore && best[b] >= teamScore) continue;
    const host = accounts[a];
    const guest = accounts[b];
    const { matchId } = await call('matches', { mode: 'coop' }, host.token, 201);
    const { ticket } = await call('matches/ticket', {}, guest.token);
    await call('matches/' + matchId + '/join', { ticket }, host.token);
    await call('matches/' + matchId + '/coop-result', { hostScore: teamScore, guestScore: teamScore, won }, host.token);
    best[a] = Math.max(best[a], teamScore);
    best[b] = Math.max(best[b], teamScore);
    added++;
  }
  console.log(added ? 'Seeded four demo accounts and ' + added + ' co-op matches.' : 'Co-op demo already seeded.');
}

if (require.main === module) seed().catch(error => {
  console.error(error.message);
  process.exitCode = 1;
});
