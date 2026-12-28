# InstaFleet v2.3.0 — Easy Self-Setup Guide

Follow this 5-minute guide to install and set up **InstaFleet** on your own PC and Android phone — no coding required.

> **Security Promise:** InstaFleet uses Meta's **official** Instagram Graph API only. It **never** asks for, sees, or stores your Instagram password or 2FA authenticator codes. Tokens and App Secrets stay encrypted on your own device (Windows DPAPI / Android Keystore).

---

## 1. Install on Windows (No Runtime Needed)

1. Unzip **`InstaFleet-Windows-Setup-v2.3.0.zip`**.
2. Double-click **`Setup-InstaFleet.cmd`** *(no administrator rights needed)*.
   - It **automatically backs up existing accounts** (`%LocalAppData%\InstaFleet\backups\`) before upgrading, installs InstaFleet to `%LocalAppData%\Programs\InstaFleet`, adds Desktop & Start Menu shortcuts, and asks if you'd like to install **FFmpeg** (only needed to burn video frames/overlays onto MP4 Reels & Videos).
3. Launch **InstaFleet** — the interactive **Easy Setup Wizard** lets you choose **Meta Unified Login** (recommended), **Classic Facebook Page Login**, **Instagram Login**, or **Already Have Tokens**. *(Upgrading later always preserves all connected accounts in `%LocalAppData%\InstaFleet\state.json`!)*

*(Prefer portable mode? Just run `app\InstaFleet.exe` directly — nothing else required.)*

---

## 2. Create Your Own Free Meta App (One-Time, ~3 Minutes)

Every person creates their own free Meta Developer App so their accounts stay private and under their own control:

1. Switch each Instagram account to **Professional** (**Creator** or **Business**, free) in the Instagram app:
   - **Settings → Account type and tools → Switch to professional account**.
2. Go to [developers.facebook.com/apps](https://developers.facebook.com/apps) and log in with a Facebook account.
3. Click **Create App** and choose:
   - **Instagram** use case (*"Manage messaging & content on Instagram"*) — simplest if you don't use Facebook Pages.
   - **Facebook Login for Business** — required if you want **100–500 linked Pages imported in one click**, **direct local MP4 uploads**, or **burned-in video overlays**.
4. Add your **Valid OAuth Redirect URIs** inside **Facebook Login for Business → Settings** *(and/or **Use cases → Instagram → Business login settings**)*:
   - **Windows 1-click sign-in:** `http://127.0.0.1:47822/oauth/callback`
   - **Android & Windows paste fallback:** `https://localhost/instafleet-callback`
5. Copy your **App ID** (top URL bar) and **App Secret** (**App settings → Basic**) into InstaFleet's **Setup Wizard Step 3** (or **Settings & Logs**).
   - *Note:* The **Instagram** use case also shows its own separate **Instagram App ID & Secret** — paste those into the Instagram fields if using Instagram Login.
6. Stay in **Development mode** and add your accounts under **App roles** (accept tester invites in Instagram → **Settings → Website permissions → Apps and websites → Tester Invites**).

### How Many Accounts Can I Connect?
| Meta App Status | Accounts Allowed |
|---|---|
| Standard Development Mode (unverified) | Up to **50** tester accounts |
| Development Mode + **Verified Meta Business Portfolio** linked | Up to **500** testers & analytics users |
| More than 500, or public users outside your team | Complete **Become a Tech Provider → App Review → Publish** |

---

## 3. Connect Your Accounts (Zero Manual ID Lookup!)

Open **Accounts → Connect** in InstaFleet:
- **Tab 1 — Browser Sign-In (Easy):** Click **Sign in in Browser** and type your username, password, and 2FA code directly on Instagram/Meta's official page. If Meta rejects `http://127.0.0.1`, paste the redirected `?code=...` URL into the fallback box.
- **Tab 2 — Paste Token (Auto-ID):** Paste a token and click **Auto-Fetch** — a single **Facebook Business** token automatically imports **all** linked Instagram Business accounts (auto-paginating past 100!).
- **Tab 3 — Bulk Paste (10–500):** Paste one token per line (`IGAA...` or `GroupName:IGAA...`) and click **Fetch & Connect All**. Tokens are resolved in parallel, encrypted immediately, and cleared from the box.

---

## 4. Make Every Post Look Unique (100–500 Accounts)

1. Open **Bulk Publisher**:
   - **Tab 1 (Media, Caption & Safety):** Pick your video/image (or public HTTPS URL) and caption template (supports `{handle}`, `{name}`, `{group}`, `{choice:Option A|Option B}`).
   - **Tab 2 (Overlays & Frame Studio):** Add a `1080×1920` border frame, heading, account bar, `"Follow {handle}"` pill, or custom logo/PNG frame. Use **`◀` / `▶`** on the Live 9:16 Preview to cycle through accounts!
   - **Tab 3 (Variations — Unique Posts):** Click **Load Smart Preset**!
     - Auto-rotates **8 curated color palettes** (`Midnight Pink`, `Cyber Cyan`, `Amber Gold`, `Emerald Pro`, `Royal Violet`, `Crimson Pulse`, `Slate Ice`, `Sunset Coral`).
     - Alternates **FramedBorder** ↔ **FloatOverVideo**, rotates logo corners, cycles headings & CTAs, rotates `---`-separated caption templates, shuffles hashtag pools, applies optional subtle FFmpeg zoom/brightness/contrast/saturation tweaks, shuffles posting order, and randomizes delay between **Stagger Min** and **Stagger Max**.
2. Check **Pre-Flight Check** for a dry-run test first, then uncheck it and click **Launch Campaign**.

---

## 5. Optional: Video Overlays (FFmpeg)

- **Image overlays** work out of the box.
- **Video/Reel overlays** require **FFmpeg**. Click **1-Click Install FFmpeg** inside the Setup Wizard or **Settings & Logs** (or run `winget install --id Gyan.FFmpeg -e` in PowerShell), then click **Re-check**.

---

## 6. Install & Sync the Android App (`InstaFleet.apk`)

1. Copy **`android\InstaFleet.apk`** (or `dist\InstaFleet.apk`) to your Android phone (Android 8.0+).
2. Open it and allow installing from that app if prompted.
3. **Sync with Windows over Wi-Fi (AES-256-GCM encrypted):**
   - On Windows: **Settings & Logs → Start Wi-Fi Sync Server**.
   - On Android: **Settings** tab → enter the shown **LAN Sync URL** (`http://192.168.x.x:47821`) and **Pairing Sync Code** → tap **Sync Now (Wi-Fi)**.
   - Not on the same Wi-Fi? Use **Export `.ifsync...`** on Windows and import on Android.

---

## 7. Official Meta API Limits to Know

- Only **Business** and **Creator** accounts are supported (personal accounts cannot connect).
- Live **profile bio**, **already-published titles/captions**, and **native interactive poll stickers** are read-only / unsupported in Meta's official API. InstaFleet manages them as synced per-account drafts with 1-tap **Copy Bio** and **Open IG**.
- Direct local MP4 uploads and burned-in video overlays require **Facebook Login for Business**; **Instagram Login** accounts publish via public HTTPS media URLs.
- Rolling 24-hour publishing limit is ~100 posts/account (checked live before posting).

---

## 8. Troubleshooting

- **"FFmpeg not found":** Click **1-Click Install FFmpeg** in **Settings & Logs** (or run `winget install --id Gyan.FFmpeg -e`), wait for it to finish, then click **Re-check**.
- **"Meta blocked http://127.0.0.1":** Add `https://localhost/instafleet-callback` to Valid OAuth Redirect URIs and use the paste-URL fallback box in **Connect → Tab 1** (or paste tokens directly in **Tab 2 / Tab 3**).
- **Android won't sync over Wi-Fi:** Ensure both PC and phone are on the same Wi-Fi network and allow port `47821` on Windows Private Network Firewall if prompted — or use offline `.ifsync` file sync.
- **Uninstall:** Windows **Installed Apps → InstaFleet → Uninstall** (your encrypted `%LOCALAPPDATA%\InstaFleet` data stays safe unless you pass `-RemoveUserData`).
