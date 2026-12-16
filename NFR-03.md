# SCRUM-71 · NFR-03 – Odozva dotykového UI

Dňa 16. 12. 2026 prešlo v dvoch spusteniach upravenej hry **36 z 36 simulovaných dotykov**. V oboch fázach každého dotyku bol čas pod 100 ms.

| Akcia | Počet | Najdlhšie zvýraznenie od stlačenia (ms) | Najdlhší čas do výsledku od uvoľnenia (ms) |
| --- | ---: | ---: | ---: |
| Otvoriť personál hotela | 6 | 45,06 | 84,20 |
| Prepnúť na reštauráciu | 6 | 50,85 | 25,71 |
| Prepnúť na plážový bar | 6 | 21,18 | 26,11 |
| Zavrieť panel | 6 | 19,05 | 21,85 |
| Priradiť – otvoriť výber | 6 | 23,74 | 47,99 |
| Vybrať zamestnanca | 6 | 24,35 | 85,54 |

## Zmeny a priebeh

V pôvodnej verzii z commitu `aa94175` trvalo prvé otvorenie personálu v samostatnej testovacej relácii 244,78 ms. V priebežnej verzii na ploche prekročili limit prvé otvorenie (115,51 ms) a jeden výber (104,73 ms). Podmienky sa medzi reláciami líšili.

- Bežné farebné tlačidlá reagujú okamžitou zmenou farby. Akcia sa potvrdzuje až po uvoľnení prsta na tlačidle.
- Po prvej snímke ostrova sa postupne pripravia grafické prvky, panel a riadky personálu. Skoré otvorenie stále funguje cez pôvodnú inicializáciu. Animácia otvorenia trvá približne 60 ms.
- Pri rezervácii zamestnanca sa zoznam tesne pred zatvorením zbytočne neprekresľuje. Pri neúspechu sa znova aktualizuje.

## Ako prebehlo meranie

Windows, Intel i5-8250U, MX130, 8 GB RAM, 1280 × 720. V samostatnej kópii Unity prehrávača 6000.6.6f1 sa použili nanovo skompilované skripty a dočasný test s virtuálnym zariadením Touchscreen. Po načítaní testovacej pozície test počkal 3 s. Trikrát otvoril personál hotela, prepol obe karty a zavrel panel. Potom postupne vytvoril požiadavky na izbu, jedlo a nápoj. Pri každej otvoril výber a vybral voľného zamestnanca.

Časovač Stopwatch sa spustil pri vložení udalosti do Unity Input System. Po WaitForEndOfFrame test pri stlačení sledoval prvú zmenu farby CanvasRenderer a po uvoľnení udalosť kliknutia aj výsledný stav UI. Pri výbere musela mať požiadavka prideleného zamestnanca a výber sa musel zavrieť. Držanie prsta približne 130 ms sa do žiadnej fázy nepočítalo.

Výsledky platia pre uvedených šesť akcií. Test nezahŕňa fyzický snímač, oneskorenie displeja, dotyk ihneď po štarte ani všetky tlačidlá hry. Na cieľovom mobile treba zopakovať rovnaké kroky a zmerať odozvu od fyzického dotyku po zmenu na obrazovke.

## Jednotlivé merania v ms

V bunkách je čas od stlačenia po zvýraznenie a čas od uvoľnenia po výsledok.

| Krok | Prvé spustenie | Druhé spustenie |
| --- | ---: | ---: |
| HotelStaffIcon | 31,29 / 64,15 | 45,06 / 84,20 |
| TabRestaurant | 3,72 / 22,77 | 11,47 / 23,70 |
| TabBar | 11,11 / 9,66 | 21,18 / 26,11 |
| CloseButton | 7,27 / 19,03 | 14,04 / 21,85 |
| HotelStaffIcon | 3,36 / 28,23 | 28,51 / 47,03 |
| TabRestaurant | 17,26 / 25,71 | 50,85 / 18,61 |
| TabBar | 13,92 / 4,75 | 14,11 / 19,68 |
| CloseButton | 8,83 / 16,47 | 3,77 / 13,55 |
| HotelStaffIcon | 16,69 / 17,26 | 21,89 / 18,42 |
| TabRestaurant | 13,36 / 6,10 | 4,39 / 16,35 |
| TabBar | 17,65 / 13,72 | 2,58 / 19,89 |
| CloseButton | 19,05 / 18,07 | 8,08 / 6,24 |
| Assign | 12,74 / 47,99 | 15,21 / 42,28 |
| Choose | 11,39 / 85,54 | 4,57 / 66,55 |
| Assign | 14,84 / 21,95 | 8,85 / 30,78 |
| Choose | 24,35 / 82,19 | 13,79 / 79,33 |
| Assign | 23,74 / 24,72 | 3,74 / 16,30 |
| Choose | 3,08 / 49,40 | 14,16 / 44,55 |
