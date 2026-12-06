# SnapBlast 2.2 — UI and account privacy patch
Apply after 2.1 and the StudyUi fix. This is a source overlay, not a complete project. Back up the project and Android app data first. Extract at the folder containing MauiProgram.cs. Run `powershell -ExecutionPolicy Bypass -File .\Install-SnapBlastBrand.ps1` (or manually copy Resources/AppIcon/appicon.svg to Resources/Images/snapblast_brand.svg). The original logo was not in the text source dump, so your existing file is used; if the app icon background is separate from its foreground, use your preferred composited logo at that destination instead.

## Ownership
The API already returns UserId. Authenticated users receive independent local JSON files under study_profiles/account_<hash>. Offline uses the old unowned files, which must not be automatically assigned to a signed-in account. Export/import explicitly transfers quiz content (not progress). Theme/audio settings remain device-wide. No MongoDB sync, encryption at rest, or remote deletion is added. Do not share a device's offline workspace if its legacy content is private. Older global high score preferences are ignored; the new keys are scoped. Uninstalling/clearing app data can remove local libraries.

## Deletion
Deleting a saved quiz purges its attempts, sessions and scoped high score. Old orphan mistakes appear only under Deleted / unavailable quiz history; they are excluded from practice and active analytics and can be removed. Sample quizzes have their own category. Practice session totals spanning multiple quizzes may remain as aggregate history, without question text.

## Build
Close Visual Studio, remove bin and obj, restore and build for net10.0-android. No backend change or new NuGet package is required if the existing API returns UserId. Test account A/B, offline, restart, deleted quiz, sample quiz, dark login, audio/haptics, and all navigation routes. No .NET SDK or device test was available here.
