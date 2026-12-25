<p align="center"><img src="docs/mark.png" width="72" alt=""></p>
<h1 align="center">RealmLink</h1>
<p align="center">
  Battle.net zeigt <strong>Installieren</strong> an, obwohl das Spiel schon auf deinem PC ist?<br>
  RealmLink kann den fehlenden Eintrag aus deinem Spielordner wiederherstellen.
</p>
<p align="center">
  <strong><a href="https://github.com/Aurylo/RealmLink/releases/download/v0.3.0/RealmLink-0.3.0-win-x64.zip">Für Windows x64 herunterladen</a></strong>
  &nbsp; · &nbsp; <a href="https://github.com/Aurylo/RealmLink/releases/tag/v0.3.0">Vorschau 0.3.0</a>
  &nbsp; · &nbsp; <a href="https://realmlink.de/">Website</a>
  &nbsp; · &nbsp; <a href="https://github.com/Aurylo/RealmLink/discussions">Diskussionen</a>
  &nbsp; · &nbsp; <a href="README.md" lang="en">English</a>
</p>
<p align="center">Windows 10 oder 11 x64 · .NET Framework 4.8 · Kostenlos · Portabel · Unsigniert</p>

![RealmLink zeigt die installierten Spiele und für die gewählte Edition den Spielordner und den Battle.net-Eintrag.](docs/preview-de.png)

## Ein Spiel wieder verknüpfen

Versuche zuerst **Spiel finden** in Battle.net. Erscheint der Fehler `BLZBNTAGT00000AF0`, prüfe, ob das Spiel noch in seinem ursprünglichen Ordner liegt. [Blizzard-Support](https://eu.support.blizzard.com/de/help/article/000029676)

1. Entpacke `RealmLink-0.3.0-win-x64.zip` und starte **RealmLink.exe** mit deinem normalen Windows-Benutzerkonto.
2. Wähle das Spiel und prüfe Edition und Pfad. Fehlt das Spiel, wähle **Ordner hinzufügen** und öffne den Hauptordner mit der Datei `.product.db`. Bei WoW liegt sie in **World of Warcraft**, eine Ebene über `_retail_` oder `_classic_`.
3. Warte, bis Battle.net alle Updates abgeschlossen hat. Wähle im Battle.net-Menü **Verlassen** und in RealmLink **Neu prüfen** (`F5`).
4. Steht dort **Eintrag fehlt**, wähle **Verknüpfen**. Prüfe den vollständigen Pfad, bevor du bestätigst. **Alle verknüpfen** erscheint ab zwei eindeutigen Treffern. Mehrere Kopien eines Spiels wählst du einzeln aus.
5. Öffne Battle.net und prüfe, ob bei der gewählten Edition **Spielen** erscheint.

> **Verknüpfung rückgängig machen**
>
> Öffne **Sicherungen** und wähle **Rückgängig**, bevor du Battle.net neu startest. Die letzte Reparatur lässt sich nur zurücknehmen, solange die Datenbank unverändert ist. Schon beim Start kann Battle.net neue Daten schreiben.

## Was bedeutet die Anzeige?

| Anzeige | Nächster Schritt |
| --- | --- |
| **Verknüpft** | Der Ordner ist in Battle.net eingetragen. Prüfe im Launcher die ausgewählte Edition. RealmLink startet das Spiel nicht. |
| **Aktion ausstehend** | Warte auf Battle.net, beende den Launcher und drücke `F5`. Bis dahin bleibt die Installation von der Einzel- und Sammelauswahl ausgeschlossen. |
| **Pfad prüfen** | Vergleiche Laufwerk und Ordner. RealmLink überschreibt keine gespeicherten Pfade. Bei WoW kann ein abweichender Pfad auch andere Editionen im selben Hauptordner betreffen. |
| **Ordner prüfen** | Prüfe, ob du den Installationsordner gewählt hast. Ein Ordner mit Replays enthält keine vollständige Installation. |
| **Nur Basisprüfung** | RealmLink hat allgemeine Installationsmerkmale geprüft. Eine spielspezifische Prüfung gibt es für diesen Titel noch nicht. |

Mit **F1** öffnest du die Hilfe zur aktuellen Auswahl. Weitere Anleitungen findest du für [WoW](https://realmlink.de/battle-net-erkennt-wow-nicht), [Overwatch](https://realmlink.de/battle-net-erkennt-overwatch-nicht), [Call of Duty](https://realmlink.de/battle-net-erkennt-call-of-duty-nicht) und [weitere Spiele](https://realmlink.de/spiele). Fehlt nur ein Spielmodus in Call of Duty, öffne im Spiel **Dateien verwalten**. RealmLink aktiviert keine Lizenzen.

## Was sich auf deinem PC ändert

RealmLink liest die Installationsdaten aus `.product.db`, auch wenn sich mehrere Editionen einen Ordner teilen. Die App prüft die lokale Version, den Pfad und ausgewählte Spieldateien. In der zentralen `product.db` des Battle.net-Update-Agenten gleicht sie Kennung, Pfad und Installationsstatus ab.

Nach deiner Bestätigung legt RealmLink unter `%LOCALAPPDATA%\RealmLink\Backups` eine Sicherung an und prüft sie. Die App ergänzt nur die ausgewählten fehlenden Einträge und ersetzt die Datenbank in einem einzigen Schritt. Sind alle Einträge vorhanden und korrekt, entfällt der Schreibvorgang. Deine Spieldateien bleiben an ihrem Platz.

Weicht der gespeicherte Pfad vom Spielordner ab, ist die Installation unvollständig oder läuft noch ein Update, kann RealmLink die Verknüpfung blockieren. Battle.net-Updates können das Datenbankformat ändern. Bei beschädigten Spieldateien nutze **Scannen und reparieren** in Battle.net.

## Download prüfen

Diese Vorschau ist nicht digital signiert. Windows kann beim Start vor einem unbekannten Herausgeber warnen. Lass die Windows-Schutzfunktionen aktiviert. RealmLink benötigt keine Administratorrechte.

Öffne PowerShell im Downloadordner und führe `Get-FileHash .\RealmLink-0.3.0-win-x64.zip -Algorithm SHA256` aus. Vergleiche den Wert mit dem Eintrag in [SHA256SUMS.txt](https://github.com/Aurylo/RealmLink/releases/download/v0.3.0/SHA256SUMS.txt). So erkennst du, ob sich die Datei verändert hat. Die Identität des Herausgebers lässt sich damit nicht bestätigen.

Neue Versionen findest du unter [Releases](https://github.com/Aurylo/RealmLink/releases). Die portable App aktualisiert sich nicht automatisch.

## Datenschutz

Die Suche und die Reparatur laufen auf deinem PC. RealmLink liest lokale Installationsdaten und Einträge aus der Windows-Registrierung. Die Spielsymbole stammen aus den jeweiligen Programmdateien. Die Spiele werden dabei nicht gestartet.

RealmLink sendet weder Spieldaten noch Nutzungsstatistiken an den Entwickler. Die Hilfe funktioniert offline. Erst **Hilfe im Browser öffnen** ruft eine feste Adresse auf realmlink.de auf. RealmLink fügt der Adresse keine lokalen Pfade oder Installationskennungen hinzu. Sicherungen können solche Daten enthalten. Bewahre sie lokal auf.

## Kompatibilität und Tests

- **WoW Retail** · Bei einer echten Installation war **Spielen** nach einer manuellen Wiederherstellung wieder verfügbar. Der [ursprüngliche Spielerbericht](https://eu.forums.blizzard.com/en/wow/t/fix-this-folder-doesnt-contain-the-correct-version-of-this-game-blzbntagt00000af0-after-moving-wow-to-another-drive/652811) beschreibt die beiden Datenbanken.
- **WoW, Overwatch und Call of Duty** · Für Offline-Simulationen kamen Kopien der Installationseinträge zum Einsatz. Die Screenshots zeigen Beispieldaten.
- **StarCraft II** · Neu in 0.3.0 ist die Prüfung der aktiven Version, des Clients, von `Support64` und `SC2Data`. Wir haben sie mit nachgebildeten Ordnern und Testdateien geprüft. Ein Test an einer echten StarCraft-II-Installation steht aus.

Entpacke [RealmLink-0.3.0-source.zip](https://github.com/Aurylo/RealmLink/releases/download/v0.3.0/RealmLink-0.3.0-source.zip) und öffne die Windows-Eingabeaufforderung im Ordner mit den Skripten. Mit `build.cmd` erstellst du `bin\RealmLink.exe`. Mit `test.cmd` prüfst du anhand synthetischer Daten gemeinsam genutzte Installationsdateien, doppelte Installationen, unterbrochene Schreibvorgänge, Sicherungen, Wiederherstellung und die WPF-Oberfläche.

## Fehler melden

Gib bei Fragen in den [GitHub-Diskussionen](https://github.com/Aurylo/RealmLink/discussions) die Windows- und RealmLink-Version, die Spieledition, den genauen Fehler und die Schritte zum Nachstellen an. Entferne persönliche Pfade und Kontodaten aus Screenshots. Behalte Datenbanken, Sicherungen und Protokolle auf deinem PC.

## Entwicklung unterstützen

RealmLink ist kostenlos. Du kannst die Entwicklung freiwillig [über PayPal unterstützen](https://paypal.biz/Aurylo).

In der portablen App zeigt ein Klick auf das Herzsymbol zunächst einen Hinweis. Erst wenn du **PayPal öffnen** wählst, öffnet sich die PayPal-Seite im Browser. Den Betrag legst du dort fest. RealmLink übermittelt keine Spieldaten an PayPal.

---

RealmLink ist ein unabhängiges Community-Projekt und steht in keiner Verbindung zu Blizzard Entertainment oder Microsoft.
