# Air Bullets — demo co-op lokal

## Backend

Di PowerShell, buka `GameBackend_Kelompok6`. Jalankan `npm ci` jika dependensi lokal belum tersedia.

```powershell
$env:ARCADE_DEMO = '1'
npm start
```

Pada terminal kedua, dari folder yang sama:

```powershell
Invoke-RestMethod http://127.0.0.1:5000/api/health
npm run seed:demo
npm test
```

Login demo memakai `paper_falcon`, `paper_kite`, `paper_osprey`, atau `paper_swift` dengan password **`11111111`**. Gunakan akun yang berbeda untuk dua instance. Akun lama tetap menggunakan password masing-masing.

Mode demo memakai `arcade-demo.db`. Mode biasa memakai `game_data.db` atau file dari `ARCADE_DB`. Migrasi otomatis menambah kolom mode dan hasil tim saat endpoint terkait pertama kali digunakan. Riwayat PvP, skor legacy, dan hasil co-op tersimpan terpisah. Tes backend membuat database sementara.

Backend bind ke `127.0.0.1:5000` secara default. Untuk port lain, set `PORT` sebelum menjalankan server. Set `ARCADE_API_URL` sebelum menjalankan seed atau membuka Unity, atau atur **Backend Base Url** di komponen ArcadeUI pada Canvas.

## Demo Unity

1. Buka proyek `GameJaringan_Kelompok6` di Unity **6000.0.72f1**, lalu buka **MainScene**. Kalau Editor sudah terbuka, keluar dari Play Mode, refresh aset, dan pilih **Reload** jika diminta.
2. Buka clone ParrelSync atau buat build Windows dari MainScene lalu buka dua instance. Pastikan keduanya memuat revisi yang sama. Unity Transport default **127.0.0.1:7777**.
3. Login dengan dua akun berbeda. Buka Multiplayer, pilih **Host Match** di satu jendela dan **Join Match** di jendela kedua.
4. Setelah countdown, gunakan **WASD/panah** untuk bergerak. **Tahan klik kiri atau Space** untuk tembakan biasa setiap 0,2 detik. **Klik kanan** menembakkan burst tiga peluru dengan cooldown lima detik.
5. Tembakan ke rekan mengurangi 1 HP tanpa poin. Kuota awal adalah 100 HP dan tiga nyawa per pemain. Setelah kehilangan satu nyawa, pesawat kembali setelah tiga detik dengan perlindungan satu detik. Pemain yang kehabisan nyawa menonton jika rekannya masih hidup.
6. Tim menang saat wave selesai dan musuh terakhir keluar dari arena atau hancur. Tim kalah saat kedua pemain kehabisan nyawa. Hanya kill musuh yang menambah **Team Score**.
7. Panel hasil menampilkan skor Host dan Client, Personal High Score, dan status simpan. Skor tertinggi mendapat YOU WIN, skor lebih rendah mendapat YOU LOSE, dan skor sama menghasilkan DRAW. Dari **Back to Menu**, buka leaderboard atau mulai Host/Join lagi. **Solo** memakai loop wave yang sama dan menyimpan rekor lokal per akun. Jika penyimpanan lokal ditolak, rekor Solo tersedia selama sesi Unity.

Arah demo memakai satu wave dari proyek yang ada. Tiga stage dan Final Boss ada di GDD versi lengkap. Arena revisi memakai reruntuhan kota, pesawat kertas, dan panel bergaya cetak.

## API lokal

| Endpoint | Fungsi |
| --- | --- |
| POST /api/register, /api/login | Daftar atau masuk dengan username dan password |
| GET /api/session, POST /api/logout | Validasi atau akhiri sesi Bearer |
| POST /api/matches dengan mode `coop` | Buat ronde co-op |
| POST /api/matches/ticket | Buat tiket pendek untuk akun yang ikut |
| POST /api/matches/:id/join | Host mengonfirmasi peserta melalui tiket |
| POST /api/matches/:id/coop-result | Host finalisasi `hostScore`, `guestScore`, dan `won`. Retry identik aman |
| GET /api/coop/highscore | Rekor co-op akun aktif |
| GET /api/coop/leaderboard | Skor terbaik per akun, maksimal 10, dengan tie-break username |

Login memakai password scrypt dengan salt dan sesi delapan jam. Untuk demo lokal, keputusan gameplay berada pada host. Backend memeriksa kepemilikan sesi host, kategori dan peserta ronde, serta mengunci hasil setelah penyimpanan pertama.

