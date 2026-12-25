# RealmLink 0.1.0 preview

Battle.net shows **Install** even though your game is still on disk? RealmLink can restore a missing launcher entry from the installation record in the game folder. It works offline and requires no account. RealmLink is an independent community project, unaffiliated with Blizzard Entertainment.

**Windows 10 or 11 x64 · .NET Framework 4.8 · Portable, unsigned preview**

[Download and instructions](https://realmlink.dociledumpling512.chatgpt.site/en.html) · [♡ Support with €1 on PayPal](https://paypal.biz/Aurylo)

![RealmLink showing detected games and their Battle.net registration status](preview.png)

## Reconnect a game

First try **Locate the game** in Battle.net. If it rejects the folder with `BLZBNTAGT00000AF0`, check whether the game is still at its original location. [Blizzard Support](https://eu.support.blizzard.com/en/help/article/18681)

1. Download `RealmLink-0.1.0-win-x64.zip` from the release. You can compare its SHA-256 hash with the matching line in `SHA256SUMS.txt`. Extract the ZIP and open **RealmLink.exe**. No installation is required.
2. Select your game and check the folder and edition. If needed, use **Add folder** to choose the directory containing `.product.db`. For WoW, select **World of Warcraft**.
3. Choose **Reconnect** for one game or **Reconnect all** for unambiguous matches. Let updates finish and choose **Exit** in the Battle.net menu when prompted. Wait for the Update Agent to close.
4. Reopen Battle.net, select the same edition and look for **Play** after any updates finish.

## What changes

RealmLink reads single and shared installation records, checks the stored path, build information, executable and data directory, then compares each product with the Update Agent’s central `product.db`. It inserts only the selected missing records in one atomic replacement. An existing match needs no write.

Each repair creates a verified checkpoint in `%LOCALAPPDATA%\RealmLink\Backups`. **Backups** offers one undo for the latest repair while the central database still matches the post-repair SHA-256 hash. Opening Battle.net can change that database and disable undo.

Conflicting paths, unsupported formats, incomplete installations and pending operations can block a repair. Use Battle.net’s repair tools for damaged files. The launcher’s internal format can change between updates.

## Privacy and safety

The app runs as the current Windows user. It has no sign-in, tracking, upload service or automatic updater. Scanning reads local installation metadata, game assets and Windows uninstall entries. Game icons come from installed executables. RealmLink does not start them. Backups can contain private folder names and installation identifiers. Keep them on your computer.

The heart opens a confirmation dialog. Only **Open PayPal** sends the fixed support link to your default browser. No game information is attached. PayPal handles the visit and any payment. Supporting the project is optional.

This preview has no publisher signature. Windows may block the app or display a warning. Keep Windows security features enabled. A matching checksum can detect changes to a file, but cannot verify the publisher. Use only your own trusted game installations. Avoid running RealmLink as administrator.

## Compatibility and testing

The manual recovery method restored **Play** for WoW Retail on a live installation. Offline simulations used copies of WoW, Overwatch and Call of Duty records. Other games depend on compatible metadata and file layouts. The original community report describes the two databases involved. [Player report](https://eu.forums.blizzard.com/en/wow/t/fix-this-folder-doesnt-contain-the-correct-version-of-this-game-blzbntagt00000af0-after-moving-wow-to-another-drive/652811)

From the repository root in Windows Command Prompt, run `build.cmd` to compile and `test.cmd` to run the regression tests.

For an issue, include the app and Windows versions, game edition, exact error and steps to reproduce. Keep databases, backups and logs private. Redact personal paths and account details from screenshots.

## Deutsch

RealmLink stellt fehlende Battle.net-Einträge aus vorhandenen Spielordnern wieder her. Die unabhängige, unsignierte Vorschau läuft offline unter Windows 10 oder 11 x64 mit .NET Framework 4.8.

[Download und Anleitung](https://realmlink.dociledumpling512.chatgpt.site/) · [♡ Mit 1 € über PayPal unterstützen](https://paypal.biz/Aurylo)

1. Versuche zuerst **Spiel finden** in Battle.net. [Blizzard-Support](https://eu.support.blizzard.com/de/help/article/18681)
2. Entpacke die Windows-ZIP und starte **RealmLink.exe**. Wähle das Spiel und prüfe die Version. Über **Ordner hinzufügen** kannst du den Hauptordner auswählen, bei WoW also **World of Warcraft**.
3. Klicke auf **Verknüpfen** oder **Alle verknüpfen**. Lass Updates abschließen und beende Battle.net auf Aufforderung über **Verlassen**. Öffne den Launcher danach erneut und prüfe, ob **Spielen** erscheint.

Unter **Sicherungen** kannst du die letzte Reparatur rückgängig machen, solange die zentrale Datenbank seitdem unverändert ist. Bei abweichenden Pfaden oder beschädigten Spieldateien nutze die Reparaturfunktionen von Battle.net.

RealmLink hat keine Telemetrie, keine Uploads und keine automatische Aktualisierung. Erst nach Bestätigung öffnet das Herz PayPal im Browser. Dabei werden keine Spieldaten übergeben. Lass den Windows-Schutz eingeschaltet und verwende nur deine eigenen vertrauenswürdigen Spielordner. Die App fordert keine Administratorrechte an.

Gib bei Fehlern die Versionen von RealmLink und Windows, die Spielversion, die Fehlermeldung und deine Schritte an. Behalte Sicherungen, Datenbanken und Protokolle auf deinem PC.
