# Produktionsplan

Windows-Programm für den Produktionsplan der Arbeitsvorbereitung. Es ersetzt die Excel-Datei „Produktionsplan_V5.xlsm“ und hat dieselben Reiter:

| Reiter | Inhalt (wie in Excel) |
| --- | --- |
| **Feinplanung** | Die Tabelle mit allen 36 Spalten: Kalender mit Wochenenden, Aufträge, Termine, Material, Laufmappe, Fertigungsschritte von Lasern bis Endmontage, Versand, Eingelagert, Ausgeliefert |
| **Eingelagert** | Fertig im Lager, noch nicht ausgeliefert: Produkt → Seriennummer → Auftrag |
| **Versandliste Vorschau** | Menge je KW der Endmontage nach Kunde und Produkt (Jahr wählbar) |
| **Versandliste** | Ausgelieferte Menge je Liefertermin-KW nach Kunde und Produkt, mit Säulen- und Kreisdiagramm |
| **Kapazitätsplanung** | Menge je Kunde und Produkt mit den Datenschnitten „Kunde“ und „Produkt“ |
| **Dropdown** | Die Liste der Abteilungen für die Auswahl oben rechts (in Excel Zelle G1) |
| **Rohbau** | Kapazitätsplanung Rohbau: benötigte gegen verfügbare Stunden, Urlaub, Differenzen |

![Logo](assets/logo-256.png)

## Starten

`Produktionsplan.exe` doppelklicken, eine Installation ist nicht nötig. Das Programm braucht nur das .NET Framework 4.8, und das ist in Windows 10 und 11 schon enthalten.

Beim ersten Start meldet Windows SmartScreen eventuell „Der Computer wurde durch Windows geschützt“, weil die Datei nicht signiert ist. Dann auf **Weitere Informationen → Trotzdem ausführen** klicken.

Beim allerersten Start fragt das Programm, ob die bisherige Excel-Datei übernommen werden soll. Später geht das jederzeit oben rechts mit **Excel übernehmen …**.

## Excel übernehmen

**Excel übernehmen …** liest die gespeicherte Excel-Datei (sie darf dabei in Excel geöffnet sein, ungespeicherte Änderungen fehlen dann aber). Vor dem Übernehmen zeigt das Programm, was es gefunden hat, und legt eine Sicherung des bisherigen Stands an. Übernommen werden:

- alle Zeilen der Feinplanung, auch die leeren Kalendertage und Hinweiszeilen wie „Inventur“ oder Feiertage
- **Kommentare** (auch Kommentarthreads mit Name und Datum), **rote Schrift** und **gelb hinterlegte Zeilen**
- der Reiter **Rohbau** – Rechnungen wie `=3*38` bleiben als Rechnung erhalten
- die Liste im Reiter **Dropdown** und die gewählte Abteilung aus G1
- welche **Kunden und Produkte in den Pivot-Tabellen ausgeblendet** waren (z. B. ET, Säulen und die „?“-Vorplanung in der Versandliste Vorschau)

Beim Übernehmen werden die Daten gleich aufgeräumt; das Programm listet auf, was ihm aufgefallen ist:

- Leerzeichen am Ende fallen weg: „Goldhofer␣“ und „Goldhofer“ sind jetzt ein Kunde, auch in den Auswertungen.
- `X` wird `x`, „In bearbeitung“ wird „in Bearbeitung“.
- KW, Jahr und Tag rechnet das Programm immer aus dem Datum aus. Falsch eingetippte Kalenderwochen gibt es damit nicht mehr.
- Text in Datumsspalten (z. B. „-“ bei Material-Wareneingang) bleibt als Text stehen.

## Mehrere Rechner

Standardmäßig liegt die Datendatei unter `Dokumente\Produktionsplan\produktionsplan.xml`. Damit alle dieselben Daten sehen:

- **Einstellungen → Andere Datei wählen …** an jedem Rechner auf dieselbe Datei auf dem Netzlaufwerk zeigen lassen, z. B. `S:\Arbeitsvorbereitung\Produktionsplanung\produktionsplan.xml`. Gibt es dort noch keine, bietet das Programm an, den aktuellen Stand dorthin zu kopieren.
- Oder `Produktionsplan.exe` zusammen mit einer `produktionsplan.xml` in einen gemeinsamen Ordner legen. Wer das Programm von dort startet, benutzt automatisch diese Datei.

Mehrere Rechner dürfen gleichzeitig arbeiten – anders als bei der Excel-Datei, die immer nur einer bearbeiten kann. Jede Eingabe sperrt die Datei kurz, liest den neuesten Stand, ändert nur diese eine Zelle und speichert. Änderungen der anderen erscheinen nach spätestens 15 Sekunden von selbst (sofort mit **F5**).

Neben der Datei legt das Programm an:

- `Sicherungen\produktionsplan_JJJJ-MM-TT.xml`: eine Sicherung pro Tag vor der ersten Änderung (die letzten 60 bleiben) und `produktionsplan_vor_Uebernahme_….xml` vor jeder Excel-Übernahme
- `produktionsplan_verlauf.csv`: wer wann was geändert hat (Zeitpunkt, Benutzer, Rechner, Reiter, Zeile, Spalte, alt, neu) – Knopf **Verlauf**

Persönliche Einstellungen (Abteilung, Spaltenbreiten, ausgeblendete Spalten, Fenstergröße, Schriftgröße) liegen unter `%APPDATA%\Produktionsplan\einstellungen.xml`.

## Reiter „Feinplanung“

Die Tabelle sieht aus wie in Excel: Wochenenden grau, Statusfarben, eine Linie zwischen den Kalenderwochen, KW/Jahr/Tag/Datum bleiben beim seitlichen Blättern stehen. Beim Start springt die Tabelle zum heutigen Datum.

| Was | Wie |
| --- | --- |
| Wert eintragen | Zelle anklicken und tippen, **Enter** speichert sofort. **F2** bearbeitet den vorhandenen Text, **Alt+Enter** macht einen Zeilenumbruch in der Zelle. Beim Tippen werden vorhandene Kunden, Produkte usw. vorgeschlagen. |
| Datum | `15.11.2026`, `15.11.26` oder `15.11.` (dieses Jahr) |
| Status | `x`, `in Bearbeitung`, `verschachtelt`, `FG` – oder Rechtsklick → **Status setzen** (auch für viele markierte Zellen auf einmal) |
| Kopieren / Einfügen | **Strg+C** / **Strg+V**, auch mehrere Zellen von und nach Excel. Ein kopierter Wert wird in alle markierten Zellen eingefügt. |
| Löschen / Ausfüllen | **Entf** leert die markierten Zellen, **Strg+D** füllt nach unten aus |
| Rückgängig | **Strg+Z** oder Knopf **Rückgängig**: nimmt eigene Eingaben in Zellen zurück, auch eingefügte und gelöschte Inhalte (nicht: gelöschte Zeilen – die stehen im Verlauf und in der Tagessicherung) |
| Filter wie in Excel | Klick auf die Überschrift: sortieren, suchen, Werte an- und abhaken. Gefilterte Spalten haben einen gelben Trichter. Rechtsklick auf eine Zelle → **Nach diesem Wert filtern**. |
| Schnellfilter | **Suchen** (alle Spalten), **Nur offene Aufträge**, **Nur offen in „Abteilung“**, **Heute** (Strg+T), **Filter löschen** |
| Zeilen | **+ Zeile einfügen** (Strg + Plus): neue Zeile darunter, gleiches Datum. **Zeile kopieren …**: beliebig viele Kopien, Seriennummer zählt hoch (TR220 068 → 069 …). **Zeile löschen** (Strg + Minus). **Bearbeiten …** (Strg+E oder Doppelklick auf KW/Jahr/Tag): alle Felder in einem Fenster. |
| Kommentare | Rechtsklick → **Kommentar …** (Umschalt+F2). Zellen mit Kommentar haben ein rotes Dreieck, der Text erscheint beim Darüberfahren. |
| Hervorheben | Rechtsklick → **Schrift rot** oder **Zeile hinterlegen** (gelb, grau, grün, blau, orange, rot) |
| Abteilung | Oben rechts wählen (Liste im Reiter Dropdown). Die Spalten der Abteilung sind hervorgehoben, „Oberfläche“ = Schleifen und Beschichtung. |
| Spalten | Rechtsklick auf die Überschrift → ausblenden / alle einblenden / Breiten zurücksetzen. Breiten lassen sich ziehen; das Programm merkt sie sich. |
| Kalender | **Kalendertage ergänzen …** legt für alle fehlenden Tage bis zu einem Datum leere Zeilen an |
| Drucken | **Drucken …** druckt die angezeigten Zeilen und Spalten quer, auf Seitenbreite verkleinert, mit Titel „Produktionsplan – Abteilung – Stand“ und den Überschriften auf jeder Seite |
| Export | **Export für Excel**: die angezeigte Tabelle als CSV |

**Farben** wie die bedingte Formatierung in Excel: `x` grün, `in Bearbeitung` gelb, `verschachtelt` orange, `FG` blau. Das Endmontagedatum wird **rot**, wenn das Material für die Endmontage erst am Endmontagetag oder später kommt, und **orange**, wenn es weniger als 14 Tage vorher kommt. Der Tooltip nennt das Materialdatum.

## Auswertungen (Eingelagert, Versandliste Vorschau, Versandliste, Kapazitätsplanung)

Die Pivot-Tabellen sind fest eingebaut und rechnen immer mit dem aktuellen Stand. „Aktualisieren“ ist nicht mehr nötig.

- **Berichtsfilter** wie die Seitenfelder in Excel (Jahr, Ausgeliefert, Eingelagert, Seriennummer): Knopf anklicken, Werte anhaken. Voreinstellung wie in der Excel-Datei, das Jahr ist immer das aktuelle Jahr. **Filter zurücksetzen** stellt das wieder her.
- **Kunden / Produkte** (Versandlisten) und die **Datenschnitte** (Kapazitätsplanung): Was hier ausgeblendet wird, gilt für alle Rechner, wie die Filter der Pivot-Tabellen in der Excel-Datei.
- **Doppelklick auf einen Wert** zeigt die dazugehörigen Zeilen in der Feinplanung, wie „Details anzeigen“ in Excel. **Alle Zeilen anzeigen** im gelben Balken hebt das wieder auf.
- **Export für Excel**: die Auswertung als CSV.

## Reiter „Rohbau“

Wie die Tabelle „Kapazitätsplanung Rohbau“: Differenz = Verfügbare Stunden − Benötigte Kapa., Stunden Differenz = Differenz − Urlaub Mitarbeiter, unten die Ergebniszeile. Negative Werte sind rot, positive grün. In den Stundenspalten sind Rechnungen erlaubt (`3*38`); beim Bearbeiten erscheint die Rechnung, sonst das Ergebnis.

## Was anders ist als in Excel

- **Liefertermin KW** wird wie die Spalte KW nach DIN/ISO gezählt. In Excel stand dort `=KALENDERWOCHE()` mit amerikanischer Zählung. Das ergab ab 2027 eine Woche Unterschied, und ohne Liefertermin stand „0“ dort. Jetzt bleibt die Zelle leer, und die Versandliste hat keine „KW 0“ mehr.
- **ET und „ET␣“**: In der Excel-Versandliste war „ET“ ausgeblendet, „ET␣“ mit Leerzeichen aber nicht. Weil das Programm beide zusammenfasst, gilt der Filter der Schreibweise ohne Leerzeichen.
- Das dritte Diagramm „Kunden“ im Blatt Versandliste war mit keinen Daten verbunden und fehlt. Das Kreisdiagramm zeigt die Anteile je Kunde.
- Datumsspalten mit „-“ färben das Endmontagedatum nicht mehr rot (in Excel zählte Text bei diesem Vergleich als „größer als jedes Datum“).

## Aus dem Quelltext bauen

Voraussetzung: .NET SDK 8 (Windows, Linux oder macOS).

```
cd produktionsplan
dotnet run -c Release --project tests/Produktionsplan.Tests.csproj   # Tests der Datenlogik
dotnet build -c Release src/Produktionsplan.csproj                   # → src/bin/Release/net48/Produktionsplan.exe
```

Der Workflow `.github/workflows/produktionsplan-windows.yml` baut und testet auf Windows. Danach startet er das Programm mit einer Beispiel-Excel-Datei (erfundene Daten). Dabei werden alle Reiter angezeigt und fotografiert, Speichern und Rückgängig geprüft und `Produktionsplan.exe` als Artefakt bereitgestellt.

Für Entwickler:
- `Produktionsplan.exe --selbsttest <Ordner> [--import <datei.xlsm>]` führt diesen Starttest aus, ohne die eigenen Daten und Einstellungen anzufassen.
- `dotnet run --project tests/Produktionsplan.Tests.csproj -- --pruefe <datei.xlsm>` übernimmt eine echte Excel-Datei zur Probe und gibt die Summen aller Auswertungen aus, zum Vergleich mit den Pivot-Tabellen.

| Ordner | Inhalt |
| --- | --- |
| `src/Model` | Daten, Spalten und Regeln, Speichern mit Sperre und Sicherung, Excel-Leser und -Übernahme, Auswertungen (ohne Oberfläche, getestet) |
| `src/UI` | Hauptfenster, die sieben Reiter, Filterliste, Dialoge, Drucken |
| `tests` | Prüfungen der Datenlogik (u. a. zwei Rechner gleichzeitig) und die Beispiel-Excel-Datei |
| `assets`, `scripts/make_icon.py` | Logo (Planungstafel mit Balken in den Statusfarben) und das Skript, das es zeichnet |
