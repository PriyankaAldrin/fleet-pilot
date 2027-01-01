# Build the Fleet Pilot app for iPhone and Android

For the team that holds the company's Apple Developer account. The app is written in Flutter; its source is the
`mobile` folder.

## Before you start

Ask the project owner for the **site address**, for example `https://fleet.company.com`. The address is built into the
app, so the site must be online first:

- It must use **https** with a certificate that phones trust (not self-signed).
- `https://<the address>/api/v1/auth/me`, opened in the phone's browser on mobile data, must answer with an
  "Unauthorized" message. That shows the phone can reach the site.

You need a Mac with **Xcode 26 or later** (Apple requires the iOS 26 SDK for uploads), **Flutter 3.50.1**, and
**CocoaPods**. For Android, also Android Studio. `flutter doctor` shows what is missing.

## What to change

| What | Where |
|---|---|
| Site address (no `/` at the end) | `app-config.json` |
| iPhone bundle id and signing team | Xcode, step 3 below. The bundle id in the project is `com.fleetpilot.fleetPilot` |
| Android application id | `applicationId` in `android/app/build.gradle.kts` |
| Version, for example `1.0.0+2` | `version` in `pubspec.yaml`. Raise the number after `+` for every upload |
| App name on the phone | `CFBundleDisplayName` in `ios/Runner/Info.plist`, `android:label` in `android/app/src/main/AndroidManifest.xml` |

The app icon, and the texts that ask for the camera and location, are already in place. The app only uses standard
https encryption, and `Info.plist` says so, so App Store Connect does not ask about it.

## iPhone: TestFlight

1. In Terminal, go to the `mobile` folder and run:

   ```bash
   flutter pub get
   ./ios/scripts/download_mlkit_bundle.sh
   ```

   The second line downloads the model that reads the odometer photo.
2. Open `ios/Runner.xcworkspace` in Xcode. Drag `ios/Runner/LatinOCRResources.bundle` from Finder onto the yellow
   **Runner** folder and tick the **Runner** target. It must be listed under **Build Phases, Copy Bundle Resources**;
   without it, reading the photo fails.
3. Target **Runner**, **Signing & Capabilities**: tick **Automatically manage signing**, choose the company's **Team**,
   and set the company's **Bundle Identifier**.
4. In App Store Connect, **Apps**, **+**, **New App**: choose iOS and the same bundle id.
5. Build:

   ```bash
   flutter build ipa --dart-define-from-file=app-config.json
   ```

6. Upload `build/ios/ipa/*.ipa` with Apple's **Transporter** app.
7. When App Store Connect has processed it, open **TestFlight** and add the testers. Members of the company's App Store
   Connect team (internal testers) can install at once. Other people (external testers) need Apple's beta review first,
   which asks for a test sign in: client code, driver number and password.

For App Store Connect's privacy questions: the app sends the driver's name or number, odometer photos, and the location at
the start and end of a shift to the company's own site. It has no advertising or tracking.

## Android: APK

1. In the `mobile` folder run:

   ```bash
   flutter pub get
   flutter build apk --dart-define-from-file=app-config.json
   ```

2. Send `build/app/outputs/flutter-apk/app-release.apk` to the phone and open it. Android asks once to allow installing
   from that source.

Without your own key the APK is signed with that computer's test key. That is fine for a first test, but an update must be
signed with the same key, so create the company's key before giving the app to all drivers:

```bash
keytool -genkey -v -keystore fleetpilot.jks -keyalg RSA -keysize 2048 -validity 10000 -alias fleetpilot
```

Then create `android/key.properties`, and keep both files out of source control, with a backup:

```
storeFile=/full/path/to/fleetpilot.jks
storePassword=...
keyAlias=fleetpilot
keyPassword=...
```

For the Play Store, use `flutter build appbundle` with the same option.

## Check it on the phone

1. Sign in with the **client code**, the **driver number** and the driver's password.
2. Choose the vehicle, photograph the odometer and start the shift.
3. Sign out. The app asks for the odometer first, then records the out time.
4. In the client's database, the newest row of `tbl_Driver_Monitoring` has the driver, vehicle, both times and both
   odometer readings.

"No connection" at sign in means the address in `app-config.json` is wrong, or the phone cannot reach the site.
