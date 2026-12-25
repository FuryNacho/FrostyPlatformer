# PlayTest – spelar spelet åt oss

Kör det riktiga spelet i ett fönster, med tangenter från en textfil, fast tid och låst slump.
Samma manus ger exakt samma körning varje gång. Då syns det direkt om en ändring påverkar spelet.

## Kontrollera allt

Körs från projektets rot. Bygger, kör alla manus (fyra samtidigt, knappt två minuter) och jämför med facit:

```powershell
dotnet run --project Tools/PlayTest -c Release -- check          # jämför med facit
dotnet run --project Tools/PlayTest -c Release -- check boss     # bara manus med "boss" i namnet
dotnet run --project Tools/PlayTest -c Release -- save           # kör och spara som nytt facit
```

| `check` skriver | Betyder | Slutkod |
|---|---|---|
| `LIKA` | Exakt som facit | 0 |
| `KÄNT FEL` | Manuset missar en kontroll, precis som i facit | 0 |
| `OLIKA` | Visar första bilden och vilka kolumner, skärmdumpar och missar som skiljer | 1 |
| `SAKNAR FACIT` | Kör `save` först | 1 |
| `KRASCH` | Körningen kraschade, avbröts eller tog över 90 sekunder | 2 |

`save` byter inte facit om någon körning kraschade. Utan filter börjar facit om från tomt, så att borttagna manus försvinner.
Med filter byts bara de valda.

Allt hamnar i `artifacts/playtest/` (inte i git): `facit/`, `senaste/` och `arbetskopior/`. Varje samtidig körning
går från en egen kopia av PlayTests bin-mapp (cirka 160 MB styck), så att ingen delar inställningar eller egna banor.
Kopiorna uppdateras vid varje körning och kan raderas när som helst.

## Köra ett manus

```powershell
dotnet build Tools/PlayTest/PlayTest.csproj -c Release
Tools/PlayTest/bin/Release/net10.0/PlayTest.exe run Tools/PlayTest/Scenarios/meny-till-bana1.txt artifacts/playtest/fore/meny-till-bana1
Tools/PlayTest/bin/Release/net10.0/PlayTest.exe compare artifacts/playtest/fore/meny-till-bana1 artifacts/playtest/efter/meny-till-bana1
```

Slutkod: `0` = bra, `1` = skillnad eller missad kontroll, `2` = krasch.

I utmappen hamnar skärmdumparna och `trace.csv`, med en rad per bild: läge, bana, hjältens plats
och fart, liv, bossens akt, antal objekt av varje sort, ett kontrollvärde för alla objekt och
(var tionde bild) ett kontrollvärde för hela skärmen.

`sound.csv` har en rad för varje bild där spelet startar, stoppar, pausar eller fortsätter ett ljud. `spelas redan` betyder
att spelet bad om ett ljud som inte hunnit ta slut, det hörs inte. `check` och `compare` jämför även den filen.

Finns det egna banor eller rekord på disken när manuset är klart kopieras de till utmappen som `egen-bana-slot1.json` och så vidare,
och jämförs byte för byte. Klockslaget i `scores.json` byts mot `låst`, annars skulle varje körning skilja.

## Manus

| Rad | Gör |
|---|---|
| `seed 1` | Vilken låst slump som används |
| `fps 60` | Bilder per sekund i spelets tid. Under 45 räknar spelet varje bild i flera logiksteg, under 20 saktar det in |
| `usermaps tva-banor` | Lägg in egna banor från `Data/tva-banor` före körningen |
| `settings trasig-sparfil` | Lägg in sparfiler från `Data/trasig-sparfil` före körningen |
| `worldmapeditor on` | Editorn kan redigera världskartan i den här körningen (`DevConfig.WorldMapEditor`) |
| `start menu` | Börja på startskärmen |
| `start map mapone 2 23` | Börja direkt på en bana, på ruta x y |
| `start boss Swarm` | Börja i en bossakt: `Mirror`, `Swarm`, `Giant`, `Acceptance` |
| `wait 60` | Vänta 60 bilder |
| `hold right+space 25` | Håll tangenter nedtryckta i 25 bilder |
| `tap enter` | Tryck och släpp (8 bilder) |
| `shot namn` | Spara skärmdump |
| `god on` / `god off` | Fyll på hjältens liv varje bild |
| `health 40` | Sätt hjältens liv en gång |
| `place 54 20` | Flytta hjälten till ruta x y |
| `above Klassnamn 1.2 0.3` | Flytta hjälten 1.2 rutor ovanför första objektet av sorten, 0.3 åt höger (kan utelämnas). Minus = under |
| `mouse 100 120` | Flytta musen (spelets pixlar, 480x270). Klicka med `tap lmouse` eller `tap rmouse` |
| `stick 0.5 -1` | Handkontrollens vänstra spak, x y från -1 till 1, uppåt är plus. Ligger kvar tills nästa `stick` |
| `bosshit 999` | Skada bossen |
| `expect state PauseState` | Kontrollera något. Se tabellen nedan |

| Kontroll | Vad den jämför |
|---|---|
| `expect map mapone`, `expect act Swarm`, `expect bosshealth 32` | Bana, bossens akt och hälsa |
| `expect count Klassnamn 4` | Antal objekt av en sort |
| `expect near Klassnamn x y tolerans` | Att ett objekt av sorten står nära rutan |
| `expect health 6`, `expect stage 1`, `expect energi 2` | Hjältens liv, avklarade banor, tagna energiklot |
| `expect played ActSting1 1` | Hur många gånger ett ljud har startat. Namnen finns i `SoundRef` |
| `expect saved EditorAudioOn True` | Vad som står i inställningsfilen på disken |
| `expect usermap slot1 Enemy 1` | Antal objekt av en typ i en sparad egen bana |
| `expect record slot1 ABC`, `expect topscore BCA` | Initialer på en egen banas rekord och överst på topplistan |

Tangenter: `left right up down`, `space` (hoppa/välj), `enter` (välj), `z` (spring), `p` (paus), `escape`, `f5` (provspela i editorn),
`leftcontrol+s` (spara i editorn). Flera samtidigt skrivs med `+`; musknapparna heter `lmouse` och `rmouse`.
Handkontrollens knappar börjar med `pad.`: `pad.a pad.b pad.x pad.start pad.back pad.dpadleft pad.dpadright pad.dpadup pad.dpaddown`.

## Bra att veta

- Spelarens riktiga sparfiler rörs inte. PlayTest har en egen mapp och nollställer inställningar,
  topplista, egna banor och rekord före varje körning.
- Datumet på sparplatserna syns på skärmen, så PlayTest låser det till 1 januari 2020.
- Manus med `MISSLYCKAS i dag` i första raden visar kända fel. De ska börja lyckas när felet är lagat.
- Inget ljud hörs, men `sound.csv` visar när ljuden startar och slutar. Hur det låter, känsla och prestanda måste testas på annat sätt.
- Skärmens kontrollvärden gäller samma dator. Jämför inte mellan två olika datorer.
- Två `run` från samma bin-mapp väntar på varandra, liksom två `check` eller `save`.
- Efter en ändring i hur `trace.csv` eller `sound.csv` räknas ut måste facit sparas om.
