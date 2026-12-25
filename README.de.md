<p align="center"><img src="docs/mark.png" width="72" alt=""></p>
<h1 align="center">RealmLink</h1>
<p align="center">
  Battle.net zeigt <strong>Installieren</strong> an, obwohl das Spiel schon auf deinem PC ist?<br>
  RealmLink kann den fehlenden Eintrag aus deinem Spielordner wiederherstellen.
</p>
<p align="center">
  <strong><a href="https://github.com/Aurylo/RealmLink/releases/download/v0.2.0/RealmLink-0.2.0-win-x64.zip">Für Windows x64 herunterladen</a></strong>
  &nbsp; · &nbsp; <a href="https://github.com/Aurylo/RealmLink/releases/tag/v0.2.0">Vorschau 0.2.0</a>
  &nbsp; · &nbsp; <a href="https://realmlink.dociledumpling512.chatgpt.site/">Website</a>
  &nbsp; · &nbsp; <a href="https://github.com/Aurylo/RealmLink/discussions">Diskussionen</a>
  &nbsp; · &nbsp; <a href="README.md" lang="en">English</a>
</p>
<p align="center">Windows 10 oder 11 · .NET Framework 4.8 · Portabel · Unsigniert</p>

![RealmLink zeigt die installierten Spiele und für die gewählte Edition den Spielordner und den Battle.net-Eintrag.](docs/preview-de.png)

## Ein Spiel wieder verknüpfen

Versuche zuerst **Spiel finden** in Battle.net. Erscheint der Fehler `BLZBNTAGT00000AF0`, prüfe, ob das Spiel noch in seinem ursprünglichen Ordner liegt. [Blizzard-Support](https://eu.support.blizzard.com/de/help/article/000029676)

1. Entpacke `RealmLink-0.2.0-win-x64.zip` und starte **RealmLink.exe** mit deinem normalen Windows-Benutzerkonto. Du brauchst weder eine Installation noch ein RealmLink-Konto.
2. Wähle das Spiel und prüfe Edition und Pfad. Fehlt es in der Liste, wähle über **Ordner hinzufügen** den Ordner mit der Datei `.product.db`. Bei WoW ist das der Hauptordner **World of Warcraft**.
3. Klicke auf **Verknüpfen** und prüfe die angezeigten Pfade vor der Bestätigung. **Alle verknüpfen** erscheint, wenn sich mindestens zwei fehlende Einträge eindeutig zuordnen lassen. Gibt es mehrere Kopien eines Spiels, wähle die gewünschte Kopie einzeln aus.
4. Warte, bis alle Updates abgeschlossen sind. Wähle im Battle.net-Menü **Verlassen**. Sobald der Update-Agent beendet ist, kann RealmLink den Eintrag wiederherstellen.
5. Öffne Battle.net nach der Reparatur erneut und wähle die verknüpfte Edition. Nach Abschluss möglicher Updates sollte dort **Spielen** stehen.

> **Verknüpfung rückgängig machen**
>
> Öffne **Sicherungen** und wähle **Rückgängig**, bevor du Battle.net neu startest. Die letzte Reparatur lässt sich nur zurücknehmen, solange die Datenbank unverändert ist. Schon beim Start kann Battle.net neue Daten schreiben.

## Was sich auf deinem PC ändert

RealmLink liest die Installationsdaten aus `.product.db`, auch wenn sich mehrere Editionen einen Ordner teilen. Die App prüft den gespeicherten Pfad, die Version, die Programmdatei und das Datenverzeichnis. Dann vergleicht sie die Einträge mit der zentralen `product.db` des Battle.net-Update-Agenten.

Nach deiner Bestätigung legt RealmLink unter `%LOCALAPPDATA%\RealmLink\Backups` eine Sicherung an und prüft sie. Die App ergänzt nur die ausgewählten fehlenden Einträge und ersetzt die Datenbank in einem einzigen Schritt. Sind alle Einträge vorhanden und korrekt, entfällt der Schreibvorgang. Deine Spieldateien bleiben an ihrem Platz.

Weicht der gespeicherte Pfad vom Spielordner ab, ist die Installation unvollständig oder läuft noch ein Update, kann RealmLink die Verknüpfung blockieren. Battle.net-Updates können das Datenbankformat ändern. Bei beschädigten Spieldateien nutze **Scannen und reparieren** in Battle.net.

## Download prüfen

Diese Vorschau ist nicht digital signiert. Windows kann beim Start vor einem unbekannten Herausgeber warnen. Lass die Windows-Schutzfunktionen aktiviert. RealmLink benötigt keine Administratorrechte.

Vergleiche den SHA-256-Prüfwert der ZIP-Datei mit dem zugehörigen Eintrag in [SHA256SUMS.txt](https://github.com/Aurylo/RealmLink/releases/download/v0.2.0/SHA256SUMS.txt). Damit kannst du Dateiänderungen erkennen. Die Identität des Herausgebers lässt sich so nicht bestätigen.

Neue Versionen findest du unter [Releases](https://github.com/Aurylo/RealmLink/releases). Die portable App aktualisiert sich nicht automatisch.

## Datenschutz

Die Suche und die Reparatur laufen auf deinem PC. RealmLink liest lokale Installationsdaten und Einträge aus der Windows-Registrierung. Die Spielsymbole stammen aus den jeweiligen Programmdateien. Die Spiele werden dabei nicht gestartet.

RealmLink sendet weder Spieldaten noch Nutzungsstatistiken an den Entwickler. Sicherungen können persönliche Ordnernamen und Installationskennungen enthalten. Bewahre sie lokal auf.

## Kompatibilität und Tests

Bei einer echten WoW-Retail-Installation war **Spielen** nach der manuellen Wiederherstellung wieder verfügbar. Für Offline-Simulationen kamen Kopien von Einträgen für WoW, Overwatch und Call of Duty zum Einsatz. Bei anderen Spielen hängt die Kompatibilität von Ordnerstruktur und Installationsdaten ab. Der [ursprüngliche Spielerbericht](https://eu.forums.blizzard.com/en/wow/t/fix-this-folder-doesnt-contain-the-correct-version-of-this-game-blzbntagt00000af0-after-moving-wow-to-another-drive/652811) beschreibt die beiden Datenbanken.

Entpacke [RealmLink-0.2.0-source.zip](https://github.com/Aurylo/RealmLink/releases/download/v0.2.0/RealmLink-0.2.0-source.zip) und öffne die Windows-Eingabeaufforderung im Ordner mit den Skripten. Mit `build.cmd` erstellst du `bin\RealmLink.exe`. Mit `test.cmd` prüfst du anhand synthetischer Daten gemeinsam genutzte Installationsdateien, doppelte Installationen, unterbrochene Schreibvorgänge, Sicherungen, Wiederherstellung und die WPF-Oberfläche.

## Fehler melden

Gib bei Fragen in den [GitHub-Diskussionen](https://github.com/Aurylo/RealmLink/discussions) die Windows- und RealmLink-Version, die Spieledition, den genauen Fehler und die Schritte zum Nachstellen an. Entferne persönliche Pfade und Kontodaten aus Screenshots. Behalte Datenbanken, Sicherungen und Protokolle auf deinem PC.

## Entwicklung unterstützen

RealmLink ist kostenlos. Du kannst die Entwicklung freiwillig [über PayPal unterstützen](https://paypal.biz/Aurylo).

In der portablen App zeigt ein Klick auf das Herzsymbol zunächst einen Hinweis. Erst wenn du **PayPal öffnen** wählst, öffnet sich die PayPal-Seite im Browser. Den Betrag legst du dort fest. RealmLink übermittelt keine Spieldaten an PayPal.

---

RealmLink ist ein unabhängiges Community-Projekt und steht in keiner Verbindung zu Blizzard Entertainment oder Microsoft.
