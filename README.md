# InstaFleet

A lightweight, open-source multi-account **Instagram Business & Creator** manager for **Windows** (`.NET 9` WPF) and **Android** (native Java, zero bloat), powered exclusively by the **official Meta Graph API** (`v27.0` default, configurable) with **end-to-end encrypted two-way Windows ↔ Android sync**.

## Downloads

Pre-built binaries are attached under [**Releases**](../../releases):
- **`InstaFleet-Windows-Setup-v2.3.0.zip`** — Upgrade-safe 1-click Windows installer (`Setup-InstaFleet.cmd`, self-contained `InstaFleet.exe`, `SETUP_GUIDE.md`, and `android/InstaFleet.apk`; auto-backs up existing accounts and offers optional FFmpeg install).
- **`InstaFleet.exe`** — Standalone single-file Windows 10/11 (x64) executable (no `.NET` runtime install required; interactive **Easy Setup Wizard**, Meta **v27.0 Unified Login**, automatic upgrade backups, and Graph API version typo guard).
- **`InstaFleet.apk`** — Signed Android APK (`minSdk 26` / Android 8.0+, `targetSdk 35` / Android 15; `versionCode=6`, `v2.3.0` with Unified Login `config_id`, `/me/assigned_instagram_accounts`, Graph API version typo guard, atomic `.bak` upgrade recovery, and in-place keystore compatibility).

> **New user?** See **[SETUP_GUIDE.md](SETUP_GUIDE.md)** for a 5-minute plain-English walkthrough (Meta App creation, connecting 1–500 accounts, Unique Post Variations, FFmpeg video overlays, and Android Wi-Fi sync).

## Features

### Windows Desktop (`src/InstaFleet.App` + `src/InstaFleet.Core`)
- **Fleet Dashboard**: KPI cards (accounts, views, reach, followers, interactions, engagement rate, unreplied comments, 24h quota), 14-day native vector bar chart, publishing status donut chart, top accounts table, and health alerts.
- **First-Run Easy Setup Wizard**: Opens automatically on first launch (re-open anytime from **★ Setup Wizard** in the sidebar) — walks anyone through Meta App creation, Redirect URIs, DPAPI-encrypted App ID/Secret setup, connecting accounts, and 1-click FFmpeg installation.
- **100–500 Accounts Management**: Virtualized grid with group/health filters, 1-click **Browser Sign-In** (with HTTPS paste fallback), **Paste Token Auto-ID** (auto-paginates past 100 linked Facebook Business Pages), **Bulk Paste (10–500 tokens)**, **bulk CSV import**, and **CSV analytics export** (tokens excluded, formula-injection safe).
- **Bulk Publisher & Unique Post Variations**: Publish Reels, Videos, Images, or Stories across selected or all profiles:
  - Resumable chunked local video upload (`rupload.facebook.com`) for *Facebook Login for Business* accounts, plus public HTTPS URL publishing for *Facebook Business* and *Instagram Login* accounts.
  - **Tab 3 — Variations (Unique Posts)**: Rotate 8 curated color palettes, alternate Framed/Float overlays, rotate logo corners, cycle headings & CTAs, rotate `---`-separated caption templates + `{choice:a|b}` spintax, shuffle hashtag pools, optional subtle FFmpeg visual tweaks, shuffled posting order, and randomized `[Stagger Min..Stagger Max]` timing — with **`◀`/`▶`** live 9:16 preview cycling!
  - Live `content_publishing_limit` quota check, stagger delay, bounded concurrency (1–10), exponential backoff retries, optional **Pre-Flight Check**, Pause/Resume from saved container checkpoints, and idempotency guards.
- **Overlays & Frame Studio**: Wrap videos in a `1080×1920` **Framed Border** or float translucent badges over the video (heading, account bar, `"Follow {handle}"` pill CTA, custom PNG frames or corner logos), with **per-account custom overrides** and live 9:16 WYSIWYG preview. Image overlays bake natively via WPF; video overlays composite via **FFmpeg** (`winget install Gyan.FFmpeg`).
- **Edit & Drafts**: Bulk-edit bio targets (`150` chars), default titles, `@mentions`, `#hashtags`, and poll prompts (A/B) across selected accounts, with 1-click **Copy Bio** and **Open IG**.
- **Job Monitor & Ledger**: Live per-account state machine, container IDs, published media IDs, permalinks, HTTP/Meta error codes, timestamped timeline, and CSV audit export.
- **Views & Comments**: Unified comment inbox with bulk reply, hide/unhide, and delete, plus media performance metrics (`views`, `reach`, `likes`, `comments`, `shares`, `saves`, Reels `skip %`).

### Android App (`android_apk/` + `android/`)
- **`android_apk/`**: Lightweight native Android Java app (compiled directly with Android SDK 35 `aapt2` / `d8` / `apksigner` into `InstaFleet.apk`) featuring **4 simple bottom tabs**:
  1. **Dashboard** — Views, reach, followers, engagement, quota, 14-day growth chart, alerts, top accounts, and recent posts.
  2. **Post** — Media picker / public HTTPS URL, `REELS`/`VIDEO`/`IMAGE`/`STORY`, title/caption tokens, `@mentions`, `#hashtags`, poll prompt draft, overlay plan, stagger, Pre-Flight Check, and live queue status.
  3. **Edit** — Bulk-edit bio/title/mentions/hashtags/polls/overlay drafts, **Copy Bio**, **Open IG**, and live comment moderation (reply, hide/unhide, delete).
  4. **Settings** — Link official accounts (encrypted in **Android Keystore AES-256-GCM**), Meta Graph API settings, and **Windows ↔ Android encrypted sync**.
- **`android/`**: Optional Kotlin + Jetpack Compose project layout for Android Studio.

### Encrypted Windows ↔ Android Sync
- **Two-way Wi-Fi LAN Sync**: On Windows, go to **Settings & Logs → Start Wi-Fi Sync Server**. Enter the shown **LAN Sync URL** (`http://192.168.x.x:47821`) and **Pairing Sync Code** (`XXXX-XXXX-XXXX`) on Android under **Settings → Sync Now (Wi-Fi)**.
- **Offline `.ifsync` File Sync**: Export/Import encrypted `.ifsync` bundles when devices aren't on the same Wi-Fi.
- **Security**: `PBKDF2-HMAC-SHA256` (100,000 iterations) + **`AES-256-GCM`** payload encryption with `HMAC-SHA256` request auth and `±5 min` anti-replay timestamps. Live tokens are stored encrypted at rest via **Windows DPAPI** (`CurrentUser`) and **Android Keystore** (`AES-256-GCM`).

## Official Meta Instagram Graph API Boundaries

InstaFleet strictly uses Meta's **official** APIs (no scraping, no password storage, no anti-bot bypass):
- Only **Business and Creator** accounts are supported.
- Resumable local video uploads (and video overlays) require **Facebook Login for Business**; **Instagram Login** accounts require public HTTPS media URLs.
- Live **profile bio/avatar/username**, **already-published titles/captions**, and **native interactive poll stickers** are **read-only / unsupported** in Meta's official API. InstaFleet manages those as synced per-account drafts with 1-tap Copy and Open IG shortcuts.

## Building from Source

### Windows (.NET 9 SDK)
```powershell
# Run automated tests (16 unit/integration/sync tests)
dotnet run --project tests\InstaFleet.Core.Tests\InstaFleet.Core.Tests.csproj -c Release

# Run the desktop app
dotnet run --project src\InstaFleet.App\InstaFleet.App.csproj -c Release

# Publish standalone single-file exe
dotnet publish src\InstaFleet.App\InstaFleet.App.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o dist\win_exe
```

### Android (Android SDK 35 + JDK 17)
Compile `android_apk/` using `aapt2`, `javac` (with `core-lambda-stubs.jar`), `d8`, `zipalign`, and `apksigner` with your own signing keystore (never commit `.jks` files).

## License

Released under the [MIT License](LICENSE).
