<p align="center"><img src="docs/mark.png" width="72" alt=""></p>
<h1 align="center">RealmLink</h1>
<p align="center">
  Does Battle.net show <strong>Install</strong> for a game you already have?<br>
  RealmLink can restore the missing launcher entry from your game folder.
</p>
<p align="center">
  <strong><a href="https://github.com/Aurylo/RealmLink/releases/download/v0.3.0/RealmLink-0.3.0-win-x64.zip">Download for Windows x64</a></strong>
  &nbsp; · &nbsp; <a href="https://github.com/Aurylo/RealmLink/releases/tag/v0.3.0">0.3.0 preview</a>
  &nbsp; · &nbsp; <a href="https://realmlink.de/en">Website</a>
  &nbsp; · &nbsp; <a href="https://github.com/Aurylo/RealmLink/discussions">Discussions</a>
  &nbsp; · &nbsp; <a href="README.de.md" lang="de">Deutsch</a>
</p>
<p align="center">Windows 10 or 11 x64 · .NET Framework 4.8 · Free · Portable · Unsigned</p>

![RealmLink lists local games and shows the selected edition, installation path and Battle.net entry.](preview.png)

## Reconnect a game

Try **Locate the game** in Battle.net first. If you see `BLZBNTAGT00000AF0`, check that the game is still in its original folder. [Blizzard Support](https://eu.support.blizzard.com/en/help/article/000029676)

1. Extract `RealmLink-0.3.0-win-x64.zip` and open **RealmLink.exe** as your regular Windows user.
2. Select the game and check the edition and path. If the game is missing, select **Add folder** and choose the folder containing `.product.db`. For WoW, this is **World of Warcraft**, one level above `_retail_` or `_classic_`.
3. Wait for updates to finish. Choose **Exit** from the Battle.net menu, then select **Rescan** (`F5`) in RealmLink.
4. If you see **Link missing**, select **Reconnect**. Review the full path before confirming. **Reconnect all** appears when at least two missing entries have unambiguous matches. If you have multiple copies, select the one you want individually.
5. Reopen Battle.net, select the same edition and check for **Play**.

> **Undo a repair**
>
> Open **Backups** and select **Undo repair** before restarting Battle.net. You can undo the last repair only while the database is unchanged. The launcher may update it at startup.

## What the status means

| Status | What to do |
| --- | --- |
| **Connected** | Battle.net has this folder on record. Check the edition in the launcher. RealmLink does not start the game. |
| **Action pending** | Wait for Battle.net to finish, exit the launcher and press `F5`. Until then, neither reconnect option will include this installation. |
| **Check path** | Check the drive letter and folder. RealmLink leaves existing paths unchanged. For WoW, a mismatch can affect other editions in the same folder. |
| **Check folder** | Make sure you selected the installation folder. A folder containing replays alone is not a game installation. |
| **Basic check only** | RealmLink checked common installation files. There is no game-specific check for this title yet. |

Press **F1** for help with the selected game. See the guides for [WoW](https://realmlink.de/battle-net-not-detecting-wow), [Overwatch](https://realmlink.de/battle-net-not-detecting-overwatch), [Call of Duty](https://realmlink.de/battle-net-not-detecting-call-of-duty) and [other games](https://realmlink.de/games). If only a Call of Duty mode is missing, open **Manage Files** in the game. RealmLink cannot activate licenses.

## What changes on your PC

RealmLink reads the installation records in `.product.db`, including folders shared by multiple editions. It checks the local build, path and selected game files. In the Battle.net Update Agent’s central `product.db`, it checks the product identifiers, path and installation status.

After you confirm, RealmLink saves and verifies a backup in `%LOCALAPPDATA%\RealmLink\Backups`. It adds only the selected missing entries in one atomic database replacement. If all entries already match, it skips the write. Your game files stay in place.

Conflicting paths, incomplete installations, pending updates and unsupported formats can block a repair. Battle.net updates can change the database format. For damaged game files, use **Scan and Repair** in Battle.net.

## Verify your download

This preview is unsigned. Windows may display an unknown publisher warning or block the app. Keep Windows security features enabled. RealmLink does not require administrator privileges.

Open PowerShell in your download folder and run `Get-FileHash .\RealmLink-0.3.0-win-x64.zip -Algorithm SHA256`. Compare the result with the ZIP’s entry in [SHA256SUMS.txt](https://github.com/Aurylo/RealmLink/releases/download/v0.3.0/SHA256SUMS.txt). This check can detect changes to the file but cannot identify its publisher.

Get updates from [Releases](https://github.com/Aurylo/RealmLink/releases). The portable app does not update itself.

## Privacy

Scanning and repair run on your PC. RealmLink reads installation records and Windows registry entries. It extracts game icons from local executables without launching the games.

RealmLink sends no game data or usage statistics to the developer. The in-app help works offline. Selecting **Open help in browser** opens a fixed page on realmlink.de. RealmLink adds no local paths or installation IDs to the address. Backups can contain these details. Keep them on your computer.

## Compatibility and tests

- **WoW Retail** · The manual recovery method restored **Play** on a live installation. The [original player report](https://eu.forums.blizzard.com/en/wow/t/fix-this-folder-doesnt-contain-the-correct-version-of-this-game-blzbntagt00000af0-after-moving-wow-to-another-drive/652811) describes the two databases involved.
- **WoW, Overwatch and Call of Duty** · Offline simulations used copies of installation records. Screenshots show sample data.
- **StarCraft II** · Version 0.3.0 checks the active build, client, `Support64` and `SC2Data`. We tested these checks with simulated folders and test files. We have yet to verify them on a live StarCraft II installation.

Extract [RealmLink-0.3.0-source.zip](https://github.com/Aurylo/RealmLink/releases/download/v0.3.0/RealmLink-0.3.0-source.zip), open Command Prompt in the folder containing the scripts and run `build.cmd`. The output is `bin\RealmLink.exe`. Run `test.cmd` to check shared records, duplicate installations, interrupted writes, backup integrity, undo and the WPF interface with synthetic data.

## Report a problem

In [GitHub Discussions](https://github.com/Aurylo/RealmLink/discussions), include your Windows and RealmLink versions, game edition, exact error and steps to reproduce it. Remove personal paths and account details from screenshots. Keep databases, backups and logs private.

## Support development

RealmLink is free. You can [support development via PayPal](https://paypal.biz/Aurylo) if you like.

In the portable app, selecting the heart icon shows a confirmation dialog. Your browser opens only after you select **Open PayPal**. You choose the amount on PayPal. RealmLink sends no game data to PayPal.

---

RealmLink is an independent community project with no affiliation to Blizzard Entertainment or Microsoft.
