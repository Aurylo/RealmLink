<p align="center"><img src="docs/mark.png" width="72" alt=""></p>
<h1 align="center">RealmLink</h1>
<p align="center">
  Battle.net shows <strong>Install</strong> even though the game is on your PC?<br>
  RealmLink can restore the missing launcher entry from your game folder.
</p>
<p align="center">
  <strong><a href="https://github.com/Aurylo/RealmLink/releases/download/v0.2.0/RealmLink-0.2.0-win-x64.zip">Download for Windows x64</a></strong>
  &nbsp; · &nbsp; <a href="https://github.com/Aurylo/RealmLink/releases/tag/v0.2.0">0.2.0 preview</a>
  &nbsp; · &nbsp; <a href="https://realmlink.dociledumpling512.chatgpt.site/en.html">Website</a>
  &nbsp; · &nbsp; <a href="https://github.com/Aurylo/RealmLink/discussions">Discussions</a>
  &nbsp; · &nbsp; <a href="README.de.md" lang="de">Deutsch</a>
</p>
<p align="center">Windows 10 or 11 · .NET Framework 4.8 · Portable · Unsigned</p>

![RealmLink lists local games and shows the selected edition, installation path and Battle.net entry.](preview.png)

## Reconnect a game

Try **Locate the game** in Battle.net first. If you see `BLZBNTAGT00000AF0`, check that the game is still in its original folder. [Blizzard Support](https://eu.support.blizzard.com/en/help/article/18681)

1. Extract `RealmLink-0.2.0-win-x64.zip` and open **RealmLink.exe** as your regular Windows user. No setup or RealmLink account is required.
2. Select the game and check the edition and path. If it’s missing from the list, use **Add folder** and choose the folder containing `.product.db`. For WoW, choose the main **World of Warcraft** folder.
3. Select **Reconnect** and review the paths before confirming. **Reconnect all** appears when at least two missing entries have unambiguous matches. If you have multiple copies of a game, select the one you want individually.
4. Let updates finish and choose **Exit** in the Battle.net menu. RealmLink waits for the Update Agent to close. When the repair finishes, reopen Battle.net, select the same edition and look for **Play** after any updates.

> **Changed your mind?** Choose **Backups → Undo repair** before reopening Battle.net. You can undo the latest repair once, as long as the database still matches its post-repair SHA-256 hash. Opening the launcher can change it.

## What changes on your PC

RealmLink reads the installation records in `.product.db`, including folders shared by multiple editions. It checks the stored path, build, executable and data directory against the local installation, then compares the records with the Battle.net Update Agent’s central `product.db`.

After you confirm, RealmLink saves and verifies a backup in `%LOCALAPPDATA%\RealmLink\Backups`. It adds only the selected missing entries in one atomic database replacement. If all entries already match, it skips the write. Your game files stay in place.

Conflicting paths, incomplete installations, pending updates and unsupported formats can block a repair. Battle.net updates can change the database format. For damaged game files, use **Scan and Repair** in Battle.net.

## Safety and privacy

- **Unsigned preview.** Windows may warn you or block the app. Keep Windows security features enabled. Use only your own trusted installations and avoid running as administrator.
- **Check the download.** Compare the ZIP’s SHA-256 hash with its entry in [SHA256SUMS.txt](https://github.com/Aurylo/RealmLink/releases/download/v0.2.0/SHA256SUMS.txt). A match helps detect file changes but cannot identify the publisher.
- **Offline operation.** RealmLink reads local game metadata and Windows uninstall entries. It extracts icons from installed executables without launching them. There’s no telemetry, upload service or automatic updater. Keep backups private because they may contain personal paths and installation IDs.

## Compatibility and tests

The manual recovery method restored **Play** on a live WoW Retail installation. Offline simulations used copies of WoW, Overwatch and Call of Duty records. Other games depend on their file layout and metadata. The [original player report](https://eu.forums.blizzard.com/en/wow/t/fix-this-folder-doesnt-contain-the-correct-version-of-this-game-blzbntagt00000af0-after-moving-wow-to-another-drive/652811) describes the two databases involved.

Extract [RealmLink-0.2.0-source.zip](https://github.com/Aurylo/RealmLink/releases/download/v0.2.0/RealmLink-0.2.0-source.zip), open Command Prompt in the folder containing the scripts and run `build.cmd`. The output is `bin\RealmLink.exe`. Run `test.cmd` to check shared records, duplicate installations, interrupted writes, backup integrity, undo and the WPF interface with synthetic data.

## Help and support

In [GitHub Discussions](https://github.com/Aurylo/RealmLink/discussions), include your Windows and RealmLink versions, game edition, exact error and steps to reproduce it. Remove personal paths and account details from screenshots. Keep databases, backups and logs private.

RealmLink is free and independent of Blizzard Entertainment. If it helped, you can [leave a €1 tip via PayPal](https://paypal.biz/Aurylo). In the portable app, the heart opens a confirmation dialog. **Open PayPal** opens your browser without sending game data. You choose and confirm the amount on PayPal.
