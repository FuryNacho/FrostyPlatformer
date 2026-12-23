# PlayTest – spelar spelet åt oss

Kör det riktiga spelet i ett fönster, med tangenter från en textfil, fast tid och låst slump.
Samma manus ger exakt samma körning varje gång. Då syns det direkt om en ändring påverkar spelet.

## Köra

```powershell
dotnet build Tools/PlayTest/PlayTest.csproj -c Release
Tools/PlayTest/bin/Release/net8.0/PlayTest.exe run Tools/PlayTest/Scenarios/meny-till-bana1.txt artifacts/playtest/fore/meny-till-bana1
Tools/PlayTest/bin/Release/net8.0/PlayTest.exe compare artifacts/playtest/fore/meny-till-bana1 artifacts/playtest/efter/meny-till-bana1
```

Slutkod: `0` = bra, `1` = skillnad eller missad kontroll, `2` = krasch.

I utmappen hamnar skärmdumparna och `trace.csv`, med en rad per bild: läge, bana, hjältens plats
och fart, liv, bossens akt, antal objekt av varje sort, ett kontrollvärde för alla objekt och
(var tionde bild) ett kontrollvärde för hela skärmen.

## Manus

| Rad | Gör |
|---|---|
| `seed 1` | Vilken låst slump som används |
| `fps 60` | Bilder per sekund i spelets tid |
| `usermaps tva-banor` | Lägg in egna banor från `Data/tva-banor` före körningen |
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
| `mouse 100 120` | Flytta musen (spelets pixlar, 480x270). Klicka med `tap lmouse` eller `tap rmouse` |
| `bosshit 999` | Skada bossen |
| `expect state PauseState` | Kontrollera något. Se tabellen nedan |

| Kontroll | Vad den jämför |
|---|---|
| `expect map mapone`, `expect act Swarm`, `expect bosshealth 32` | Bana, bossens akt och hälsa |
| `expect count Klassnamn 4` | Antal objekt av en sort |
| `expect near Klassnamn x y tolerans` | Att ett objekt av sorten står nära rutan |
| `expect health 6`, `expect stage 1`, `expect energi 2` | Hjältens liv, avklarade banor, tagna energiklot |
| `expect saved EditorAudioOn True` | Vad som står i inställningsfilen på disken |
| `expect usermap slot1 Enemy 1` | Antal objekt av en typ i en sparad egen bana |
| `expect record slot1 ABC`, `expect topscore BCA` | Initialer på en egen banas rekord och överst på topplistan |

Tangenter: `left right up down`, `space` (hoppa/välj), `enter` (välj), `z` (spring), `p` (paus), `escape`, `f5` (provspela i editorn),
`leftcontrol+s` (spara i editorn). Flera samtidigt skrivs med `+`; musknapparna heter `lmouse` och `rmouse`.

## Bra att veta

- Spelarens riktiga sparfiler rörs inte. PlayTest har en egen mapp och nollställer inställningar,
  topplista, egna banor och rekord före varje körning.
- Datumet på sparplatserna syns på skärmen, så PlayTest låser det till 1 januari 2020.
- Manus med `MISSLYCKAS i dag` i första raden visar kända fel. De ska börja lyckas när felet är lagat.
- Ljudet är av. Ljud, känsla och prestanda måste testas på annat sätt.
- Skärmens kontrollvärden gäller samma dator. Jämför inte mellan två olika datorer.
- Körningar som startas samtidigt väntar på varandra.
