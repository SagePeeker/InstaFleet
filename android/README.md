# InstaFleet Android (4-Tab Kotlin + Jetpack Compose)

A lightweight native Android companion project (`minSdk 26`, `targetSdk 35`, zero Retrofit/OkHttp/chart bloat) with **4 simple bottom tabs**:

1. **Dashboard**: Combined views, reach, followers, engagement rate, quota usage, 14-day native Canvas growth bar chart, attention alerts, and Top Accounts leaderboard.
2. **Post**: Media picker / public HTTPS URL, `REELS`/`VIDEO`/`IMAGE`/`STORY`, title/caption tokens (`{handle}`, `{name}`, `{choice:a|b}`), `@mentions`, `#hashtags`, Poll prompt draft, overlay/frame plan, stagger delay, quota guard, Dry-Run toggle, and live queue status.
3. **Edit**: Bulk-update bio drafts, default post titles, `@mentions`, `#hashtags`, poll prompts (A/B), and overlay headings/CTAs across selected or all accounts in one tap, with **Copy Bio** and **Open IG** shortcuts.
4. **Settings**: Link authorized Instagram Business/Creator accounts (tokens stored in Android Keystore `EncryptedSharedPreferences`), Meta Graph API version (`v27.0`), stagger/quota defaults, and Demo Sandbox (`24` / `100` / `Clear`).

## Official Meta Instagram API Limits

- Live **bio**, **profile picture**, **already-published titles/captions**, and **native interactive poll stickers** are **not writable** via Meta's official Instagram Graph API.
- InstaFleet saves bio/title/poll drafts per account so you can reuse them on upcoming posts or copy into the Instagram app in one tap.

## Building the APK

This PC currently has JDK 21 installed, **not** the Android SDK or Gradle, so the `.apk` could not be compiled in-place. To build the `.apk`:

1. Install **Android Studio** (or Android command-line tools with SDK 35 + Build Tools 35.0.0).
2. Open `C:\Users\USER\.gemini\antigravity\scratch\InstaFleet\android` in Android Studio and let Gradle sync.
3. Run **Build → Build Bundle(s) / APK(s) → Build APK(s)** (or `./gradlew assembleRelease` once Gradle wrapper is generated).
