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
| `start menu` | Börja på startskärmen |
| `start map mapone 2 23` | Börja direkt på en bana, på ruta x y |
| `start boss Swarm` | Börja i en bossakt: `Mirror`, `Swarm`, `Giant`, `Acceptance` |
| `wait 60` | Vänta 60 bilder |
| `hold right+space 25` | Håll tangenter nedtryckta i 25 bilder |
| `tap enter` | Tryck och släpp (8 bilder) |
| `shot namn` | Spara skärmdump |
| `god on` / `god off` | Fyll på hjältens liv varje bild |
| `bosshit 999` | Skada bossen |
| `expect state PauseState` | Kontrollera läget. Finns även `map`, `act` och `count Klassnamn antal` |

Tangenter: `left right up down`, `space` (hoppa/välj), `enter` (välj), `z` (spring), `p` (paus), `escape`.

## Bra att veta

- Spelarens riktiga sparfiler rörs inte. PlayTest har en egen mapp och nollställer den varje gång.
- Ljudet är av. Ljud, känsla och prestanda måste testas på annat sätt.
- Skärmens kontrollvärden gäller samma dator. Jämför inte mellan två olika datorer.
- Körningar som startas samtidigt väntar på varandra.
