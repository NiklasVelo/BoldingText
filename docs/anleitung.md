# Kurzanleitung

[Full guide in English](user-guide.md)

BoldingText macht die ersten Buchstaben der Wörter fett, direkt über dem Text, den du gerade liest:
**So** **si**eht **d**as **a**us.

Das Programm selbst gibt es bisher nur auf Englisch.

## Starten

Du brauchst einen Computer mit Windows 11 oder mit Windows 10 ab Version 2004 (64 Bit).

1. **Herunterladen.** Öffne die [Download-Seite](https://github.com/NiklasVelo/BoldingText/releases).
   Klicke auf die Datei, die mit `BoldingText` anfängt und mit `.zip` aufhört.
   Ist die Seite leer, gibt es noch keine fertige Version.
2. **Entpacken.** Klicke mit der rechten Maustaste auf die ZIP-Datei. Wähle **Alle extrahieren**.
   Lass alle Dateien zusammen in dem neuen Ordner.
3. **Starten.** Öffne den neuen Ordner. Suche die Datei **BoldingText** vom Typ **Anwendung**. Klicke doppelt darauf.
4. **Ausprobieren.** Öffne ein Fenster mit Text, zum Beispiel im Editor oder in Microsoft Edge.
   Halte **Strg** und **Umschalt** gedrückt und drücke **F9**.

### Wenn Windows warnt

Windows sagt vielleicht: "Der Computer wurde durch Windows geschützt".

BoldingText ist nicht signiert. Windows kann deshalb nicht prüfen, von wem die Datei kommt.

Mach nur weiter, wenn du die Datei von der Download-Seite oben hast. Klicke dann auf **Weitere Informationen** und
auf **Trotzdem ausführen**. Bist du unsicher, starte das Programm nicht.

Manchmal fehlt dieser Knopf, zum Beispiel bei der Arbeit oder in der Schule. Dann geht es dort nur, wenn die
zuständige Person es erlaubt.

## Benutzen

| Du möchtest | So geht es |
| --- | --- |
| Ein- oder ausschalten | **Strg+Umschalt+F9** drücken |
| Einstellungen öffnen | Doppelt auf das Symbol neben der Uhr klicken |
| Beenden | Rechtsklick auf das Symbol neben der Uhr, dann **Quit** |

Das Symbol ist ein kleines Quadrat mit "Bt". **Blau** heißt an, **grau** heißt aus.

Du siehst es nicht? Klicke auf den kleinen Pfeil neben der Uhr. Oder starte BoldingText noch einmal, dann öffnen sich
die Einstellungen.

Ein Druck gilt für den ganzen Computer, egal in welchem Fenster du gerade bist. Neue Fenster kommen von selbst dazu. Das
vordere Fenster ist zuerst dran, die anderen einen Moment später.

Du kannst ganz normal tippen, klicken und scrollen. Beim Scrollen verschwinden die fetten Buchstaben in diesem Fenster.
Sobald der Text steht, sind sie wieder da. Neue Zeilen kommen kurz danach dazu.
Ändert sich ein Wort, sieht nur dieses Wort kurz normal aus.

Hat ein Fenster keinen Text, passiert dort nichts.

## Programme, die ihren Text nicht weitergeben

Manche Programme zeigen Text, geben ihn aber nicht an Windows weiter. BoldingText erkennt die Wörter dann in einem Bild
des Fensters. Das beginnt von selbst, auch in Spielen.

- Das passiert auf deinem Computer. Das Bild wird nicht gespeichert und nicht verschickt.
- Nötig ist ein **Sprachpaket von Windows** mit Texterkennung. Fehlt es, steht das in den Einstellungen von BoldingText. Du
  findest es in den Windows-Einstellungen unter **Zeit und Sprache**.
- In einem Spiel kann es 2 Sekunden oder länger dauern, bis neuer Text fett wird.
- Es können Wörter fehlen, oder ein Buchstabe zu viel oder zu wenig wird fett.
- Spiele im exklusiven Vollbild gehen nicht. Wähle im Spiel "randlos" oder "Fenster".

## Einstellungen

Jede Änderung wirkt sofort.

- **Emphasis on**: an oder aus.
- **Length**: wie viel von jedem Wort fett ist.
- **Weight**: wie fett es ist. **SemiBold** ist am leichtesten, **Black** am stärksten.
- **Shortcut**: die Tasten zum Ein- und Ausschalten. (**Ctrl** ist Strg, **Shift** ist Umschalt.)
- **Also show the emphasis in screenshots and shared screens**: ob auch Bildschirmfotos und geteilte Bildschirme die fetten
  Buchstaben zeigen. Normalerweise zeigen sie das Original.
- **Sample text…**: ein Fenster mit Text zum Ausprobieren.
- **Quit**: beenden.

Schließt du nur das Fenster, läuft BoldingText weiter.

## Was es nicht kann

- BoldingText ist eine frühe Version. Gemacht ist es für den Editor und für normale Webseiten in Microsoft Edge.
- Bilder auf Webseiten bleiben, wie sie sind. Gescannte Seiten gehen höchstens auf einem sauberen Hintergrund. Getestet
  ist das nicht.
- Programme, die als Administrator laufen, sind nicht getestet.
- Mit einem Touchpad können die fetten Buchstaben einen Moment später verschwinden als mit dem Mausrad.
- Manche Wörter bleiben absichtlich normal, zum Beispiel Überschriften, die meisten Links und Zahlen.
- Es startet nicht von selbst mit Windows.

**Hilft es dir?** Das kann niemand versprechen. Der Nutzen ist von Mensch zu Mensch verschieden. Manche mögen es,
andere lenkt es ab. BoldingText ist kein Medizinprodukt.

## Datenschutz

Alles bleibt auf deinem Computer. BoldingText nutzt kein Internet, hat kein Konto und sammelt nichts über dich.

Solange es an ist, liest BoldingText den Text **aller Fenster, die du siehst**. **Auch ein sichtbares Passwort wird
mitgelesen.** Alles bleibt im Arbeitsspeicher deines Computers und wird nie gespeichert oder verschickt. Auch die Texterkennung
läuft auf deinem Computer.

BoldingText merkt, wenn du am Mausrad drehst oder eine Taste drückst. So kann es die fetten Buchstaben beim Scrollen
ausblenden. Welche Tasten du drückst, wird nie gespeichert.

Gespeichert werden nur deine Einstellungen: Länge, Stärke, das Tastenkürzel und ob Bildschirmfotos die fetten Buchstaben
zeigen.

## Entfernen

Beende BoldingText. Lösche dann den Ordner aus Schritt 2. Installiert wurde nichts.

Vielleicht bleibt eine kleine Datei mit deinen Einstellungen übrig. Willst du sie auch löschen, drücke **Windows** und
**R**, tippe `%APPDATA%`, drücke **Eingabe** und lösche den Ordner **BoldingText**.
