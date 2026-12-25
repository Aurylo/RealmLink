<p align="center"><img src="docs/mark.png" width="72" alt=""></p>
<h1 align="center">RealmLink</h1>
<p align="center">
  Does Battle.net show <strong>Install</strong> for a game you already have?<br>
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

Try **Locate the game** in Battle.net first. If you see `BLZBNTAGT00000AF0`, check that the game is still in its original folder. [Blizzard Support](https://eu.support.blizzard.com/en/help/article/000029676)

1. Extract `RealmLink-0.2.0-win-x64.zip` and open **RealmLink.exe** as your regular Windows user. No setup or RealmLink account is required.
2. Select the game and check the edition and path. If it’s missing from the list, use **Add folder** and choose the folder containing `.product.db`. For WoW, choose the main **World of Warcraft** folder.
3. Select **Reconnect** and review the paths before confirming. **Reconnect all** appears when at least two missing entries have unambiguous matches. If you have multiple copies of a game, select the one you want individually.
4. Wait for any updates to finish, then choose **Exit** in the Battle.net menu. RealmLink waits for the Update Agent to close before restoring the missing record.
5. Reopen Battle.net after the repair. Select the same edition and look for **Play** once any updates finish.

> **Undo a repair**
>
> Open **Backups** and select **Undo repair** before restarting Battle.net. You can undo the last repair only while the database is unchanged. The launcher may update it at startup.

## What changes on your PC

RealmLink reads the installation records in `.product.db`, including folders shared by multiple editions. It checks the stored path, build, executable and data directory against the local installation, then compares the records with the Battle.net Update Agent’s central `product.db`.

After you confirm, RealmLink saves and verifies a backup in `%LOCALAPPDATA%\RealmLink\Backups`. It adds only the selected missing entries in one atomic database replacement. If all entries already match, it skips the write. Your game files stay in place.

Conflicting paths, incomplete installations, pending updates and unsupported formats can block a repair. Battle.net updates can change the database format. For damaged game files, use **Scan and Repair** in Battle.net.

## Verify your download

This preview is unsigned. Windows may display an unknown publisher warning or block the app. Keep Windows security features enabled. RealmLink does not require administrator privileges.

Compare the ZIP’s SHA-256 hash with its entry in [SHA256SUMS.txt](https://github.com/Aurylo/RealmLink/releases/download/v0.2.0/SHA256SUMS.txt). A match helps detect file changes but cannot identify the publisher.

Get updates from [Releases](https://github.com/Aurylo/RealmLink/releases). The portable app does not update itself.

## Privacy

Scanning and repair run on your PC. RealmLink reads installation records and Windows registry entries. It extracts game icons from local executables without launching the games.

RealmLink sends no game data or usage statistics to the developer. Backups can contain personal folder names and installation IDs. Keep them on your computer.

## Compatibility and tests

The manual recovery method restored **Play** on a live WoW Retail installation. Offline simulations used copies of WoW, Overwatch and Call of Duty records. Other games depend on their file layout and metadata. The [original player report](https://eu.forums.blizzard.com/en/wow/t/fix-this-folder-doesnt-contain-the-correct-version-of-this-game-blzbntagt00000af0-after-moving-wow-to-another-drive/652811) describes the two databases involved.

Extract [RealmLink-0.2.0-source.zip](https://github.com/Aurylo/RealmLink/releases/download/v0.2.0/RealmLink-0.2.0-source.zip), open Command Prompt in the folder containing the scripts and run `build.cmd`. The output is `bin\RealmLink.exe`. Run `test.cmd` to check shared records, duplicate installations, interrupted writes, backup integrity, undo and the WPF interface with synthetic data.

## Report a problem

In [GitHub Discussions](https://github.com/Aurylo/RealmLink/discussions), include your Windows and RealmLink versions, game edition, exact error and steps to reproduce it. Remove personal paths and account details from screenshots. Keep databases, backups and logs private.

## Support development

RealmLink is free. You can [support development via PayPal](https://paypal.biz/Aurylo) if you like.

In the portable app, selecting the heart icon shows a confirmation dialog. Your browser opens only after you select **Open PayPal**. You choose the amount on PayPal. RealmLink sends no game data to PayPal.

---

RealmLink is an independent community project with no affiliation to Blizzard Entertainment or Microsoft.
