const sqlite3 = require('sqlite3').verbose();
const path = require('path');

const legacyPath = path.join(__dirname, 'game_data.db');
const demo = process.env.ARCADE_DEMO === '1';
const databasePath = demo ? path.join(__dirname, 'arcade-demo.db') : process.env.ARCADE_DB || legacyPath;
const db = new sqlite3.Database(databasePath, (err) => {
    if (err) {
        console.error('Error database:', err.message);
    } else {
        console.log('Terhubung ke database SQLite.');
    }
});

// Inisialisasi Tabel Users & Scores
db.serialize(() => {
        db.run(`CREATE TABLE IF NOT EXISTS users (
        id INTEGER PRIMARY KEY AUTOINCREMENT,
        username TEXT UNIQUE NOT NULL,
        password_hash TEXT NOT NULL,
        created_at DATETIME DEFAULT CURRENT_TIMESTAMP
    )`);

        db.run(`CREATE TABLE IF NOT EXISTS scores (
        id INTEGER PRIMARY KEY AUTOINCREMENT,
        user_id INTEGER NOT NULL,
        score INTEGER NOT NULL,
        played_at DATETIME DEFAULT CURRENT_TIMESTAMP,
        FOREIGN KEY (user_id) REFERENCES users(id)
    )`, (err) => {
        if (!err) console.log('Tabel scores siap digunakan.');
    });
});

module.exports = db;