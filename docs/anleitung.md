# Kurzanleitung

[Full guide in English](user-guide.md)

BoldingText macht die ersten Buchstaben der Wörter fett, direkt über dem Text, den du gerade liest:
**So** **si**eht **d**as **a**us.

Das Programm selbst gibt es bisher nur auf Englisch.

## Starten

Du brauchst einen Computer mit Windows 10 oder Windows 11 (64 Bit).

1. **Herunterladen.** Öffne die [Download-Seite](https://github.com/NiklasVelo/BoldingText/releases).
   Klicke auf die Datei, die mit `BoldingText` anfängt und mit `.zip` aufhört.
   Ist die Seite leer, gibt es noch keine fertige Version.
2. **Entpacken.** Klicke mit der rechten Maustaste auf die ZIP-Datei. Wähle **Alle extrahieren**.
   Lass alle Dateien zusammen in dem neuen Ordner.
3. **Starten.** Öffne den neuen Ordner. Suche die Datei **BoldingText** vom Typ **Anwendung**. Klicke doppelt darauf.
4. **Ausprobieren.** Klicke in ein Fenster mit Text, zum Beispiel im Editor oder in Microsoft Edge.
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
| Einen Bereich wählen oder wieder aufheben | **Strg+Umschalt+F10** drücken |
| Einstellungen öffnen | Doppelt auf das Symbol neben der Uhr klicken |
| Beenden | Rechtsklick auf das Symbol neben der Uhr, dann **Quit** |

Das Symbol ist ein kleines Quadrat mit "Bt". **Blau** heißt an, **grau** heißt aus.

Du siehst es nicht? Klicke auf den kleinen Pfeil neben der Uhr. Oder starte BoldingText noch einmal, dann öffnen sich
die Einstellungen.

Wechselst du das Fenster, wandern die fetten Buchstaben mit.

## Nur ein Teil des Bildschirms

1. Halte **Strg** und **Umschalt** gedrückt und drücke **F10**. Der Bildschirm wird dunkler.
2. Ziehe mit gedrückter linker Maustaste einen Rahmen um den Text.

**Esc** bricht ab. Mit **Strg+Umschalt+F10** hebst du den Bereich wieder auf.

Der Bereich gilt nur für das Fenster, in dem du gerade warst. In anderen Fenstern wird alles fett.

Er bleibt an seiner Stelle auf dem Bildschirm, auch wenn du das Fenster verschiebst. Er gilt, bis du ihn aufhebst, das
Fenster schließt oder BoldingText beendest.

Es geht auch mit einem Rechtsklick auf das Symbol neben der Uhr: **Select an area…** wählt einen Bereich, **Lift the
selected area** hebt ihn auf.

## Programme, die ihren Text nicht weitergeben

Manche Programme zeigen Text, geben ihn aber nicht an Windows weiter. BoldingText erkennt die Wörter dann in einem Bild
des Fensters. Das beginnt nach ein paar Sekunden von selbst.

- Das passiert auf deinem Computer. Das Bild wird nicht gespeichert und nicht verschickt.
- Nötig ist ein **Sprachpaket von Windows** mit Texterkennung. Fehlt es, sagt dir das eine Meldung. Du findest es in den
  Windows-Einstellungen unter **Zeit und Sprache**.
- Es können Wörter fehlen, oder ein Buchstabe zu viel oder zu wenig wird fett.
- Passwortfelder sind ausgenommen.

Manche Fenster sagen gar nicht, was sie zeigen, zum Beispiel Spiele und Remotedesktops. Dort könnte ein Passwort stehen,
ohne dass BoldingText es merkt. Deshalb wird dort von selbst nichts fett.

Du kannst dort aber mit **Strg+Umschalt+F10** selbst **einen Bereich wählen**. Dann wird der Text darin fett.

- Vorher kommt eine kurze Meldung auf Englisch. Sie sagt: Passwortfelder lassen sich hier nicht erkennen.
- **Ein sichtbares Passwort im Bereich wird mitgelesen.** Es bleibt auf deinem Computer und wird nicht gespeichert.
- Möchtest du das nicht, drücke **Strg+Umschalt+F10**, solange die Meldung da ist. Dann wird nichts gelesen.
- Sonst geht es los, wenn die Meldung verschwindet, nach etwa 9 Sekunden.
- Die Meldung kommt einmal für jedes Fenster.

Ziehe den Rahmen nur um den Text. Sind Knöpfe mit darin, klappt es vielleicht nicht.

## Einstellungen

Jede Änderung wirkt sofort.

- **Emphasis on**: an oder aus.
- **Length**: wie viel von jedem Wort fett ist.
- **Weight**: wie fett es ist. **SemiBold** ist am leichtesten, **Black** am stärksten.
- **Shortcut**: die Tasten zum Ein- und Ausschalten. (**Ctrl** ist Strg, **Shift** ist Umschalt.)
- **Area**: die Tasten, um einen Bereich zu wählen oder aufzuheben.
- **Sample text…**: ein Fenster mit Text zum Ausprobieren.
- **Quit**: beenden.

Schließt du nur das Fenster, läuft BoldingText weiter.

## Was es nicht kann

- BoldingText ist eine frühe Version. Gemacht ist es für den Editor und für normale Webseiten in Microsoft Edge.
- Bilder auf Webseiten bleiben, wie sie sind. Gescannte Seiten gehen höchstens auf einem sauberen, einfarbigen
  Hintergrund. Getestet ist das nicht.
- Fenster, die nicht sagen, was sie zeigen, bleiben ohne fette Buchstaben, außer du wählst dort einen Bereich.
- Programme, die als Administrator laufen, gehen nicht.
- Manche Wörter bleiben absichtlich normal, zum Beispiel Überschriften, die meisten Links und Zahlen.
- Es startet nicht von selbst mit Windows.

**Hilft es dir?** Das kann niemand versprechen. Der Nutzen ist von Mensch zu Mensch verschieden. Manche mögen es,
andere lenkt es ab. BoldingText ist kein Medizinprodukt.

## Datenschutz

Alles bleibt auf deinem Computer. BoldingText nutzt kein Internet, hat kein Konto und sammelt nichts über dich.

Text und Bilder vom Bildschirm sind nur im Arbeitsspeicher und werden nie gespeichert. Auch die Texterkennung läuft auf
deinem Computer. Passwortfelder, die Windows kennt, werden nicht gelesen. Sie werden aus dem Bild gelöscht, bevor Text
darin erkannt wird. Nur wenn du in einem Fenster, das nicht sagt, was es zeigt, selbst einen Bereich wählst, wird ein
sichtbares Passwort darin mitgelesen. Auch das bleibt auf deinem Computer.

Gespeichert werden nur deine Einstellungen: Länge, Stärke und die beiden Tastenkürzel. Ein gewählter Bereich wird nicht
gespeichert.

## Entfernen

Beende BoldingText. Lösche dann den Ordner aus Schritt 2. Installiert wurde nichts.

Vielleicht bleibt eine kleine Datei mit deinen Einstellungen übrig. Willst du sie auch löschen, drücke **Windows** und
**R**, tippe `%APPDATA%`, drücke **Eingabe** und lösche den Ordner **BoldingText**.
