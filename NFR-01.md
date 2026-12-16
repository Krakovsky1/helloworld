# NFR-01 – Čas do zobrazenia ostrova

**SCRUM-69 · 16. 12. 2026 · Windows 10 x64 · Unity 6000.6.6f1**

Po úprave sa pri piatich opakovaných štartoch novej hry ostrov zobrazil za **3,01 až 3,50 s**. Medián klesol z 5,52 na 3,07 s, teda približne o 44 %. Pri prvom štarte po dlhšej prestávke trvalo zobrazenie 5,96 s. Limit 5 s sa preto nedá potvrdiť pri každom štarte.

## Čo sa zmenilo

- Hra rovno načíta scénu `StarterIsland` bez úvodnej obrazovky Unity.
- Obsah okien na vylepšenie budovy, personál, pozvanie VIP hosťa, príchod hostí a odmeny vznikne až pri prvom otvorení. Pri ďalšom otvorení sa znova použije ten istý obsah.

## Meranie

Pôvodná verzia vychádzala z commitu `3c8b3d6`. Obe verzie bežali na tom istom notebooku s procesorom Intel Core i5-8250U, grafikou GeForce MX130 a 8 GB RAM. Išlo o Windows build s Direct3D 11 v okne. Merania bez editora prebehli offline. Uložené pozície pre test boli oddelené od bežnej hry.

Čas začal vytvorením procesu hry vo Windowse. Test po `WaitForEndOfFrame` kontroloval ukončenie úvodnej obrazovky, hlavnú kameru a viditeľnosť objektu `Island_Large`. Na prvej vyhovujúcej snímke zaznamenal čas a potom uložil PNG. Meranie končí pri vykreslení ostrova. Obnova uloženej hry môže ešte pokračovať.

### Porovnanie po prestávke so zatvoreným editorom

Každá hodnota predstavuje samostatné spustenie hry v sekundách. Pred štartmi novej hry sa odložila iba testovacia pozícia. Vyrovnávacia pamäť systému sa nečistila.

| Scenár | Pred úpravou | Po úprave | Do 5 s po úprave |
| --- | --- | --- | --- |
| Uložená hra, 1280 × 720, vrátane prvého štartu po prestávke | 6,40 / 5,54 / 5,53 | 5,96 / 3,07 / 3,06 | 2 z 3 |
| Nová hra, 1280 × 720 | 6,11 / 5,47 / 5,51 / 5,61 / 5,52 | 3,50 / 3,07 / 3,11 / 3,01 / 3,02 | 5 z 5 |
| Uložená hra, 1920 × 1080 | 5,77 / 5,60 / 5,80 | 3,00 / 3,12 / 3,05 | 3 z 3 |

### Skoršie merania v rozlíšení 1280 × 720

| Podmienky | Pred úpravou | Po úprave |
| --- | --- | --- |
| Bezprostredne po zostavení, otvorený editor | 56,93 / 10,97 / 11,30 | 32,28 / 23,71 / 6,94 |
| Prvé tri štarty po zatvorení editora | 27,30 / 9,67 / 8,05 | 21,57 / 10,45 / 5,47 |
| Ďalších päť štartov bez editora | 8,15 / 8,28 / 8,04 / 9,65 / 8,09 | 5,29 / 5,45 / 5,27 / 7,51 / 5,44 |

Výsledky medzi sériami kolísali. Pri porovnávaní verzií treba zachovať rovnaké podmienky a prvý štart uviesť osobitne. Meranie po reštarte počítača sa nerobilo.

## Kontrola funkčnosti

- Pri rovnakom rozlíšení sa snímky ostrova pred úpravou a po nej zhodovali aj podľa SHA-256.
- Pred otvorením okien mal každý z piatich testovaných panelov po úprave nulový počet vytvorených koreňových prvkov. Každý panel sa dal dvakrát otvoriť a zavrieť bez vytvorenia duplikátu.
- Pri teste uloženia sa zmenil počet mincí z 1 000 na 1 234. Po ďalšom spustení sa obnovilo 1 234 mincí, personál a ponuka VIP.
- Príchod hostí sa testoval s prázdnym zoznamom. Test kontroloval správanie okien, celý priebeh vlny ani výpočet odmeny neoveroval.
