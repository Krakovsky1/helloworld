# NFR-05 – Zobraziť účinok personálu do sekundy

20. 12. 2026 · Unity Editor 6000.6.6f1 · Windows · StarterIsland · Game 1920 × 1080

Všetky tri pridelenia splnili limit 1 000 ms. Najdlhšie trvala aktualizácia v bare (54,20 ms).

| Prevádzka | Obsadenosť | Nevybavené požiadavky | Čas zmeny kapacity | Čas zmeny radu |
| --- | --- | --- | ---: | ---: |
| Plážový bar | 0/2 → 1/2 | 3 → 2 | 54,20 ms | 54,20 ms |
| Reštaurácia | 0/2 → 1/2 | 2 → 1 | 17,58 ms | 17,58 ms |
| Hotel | 0/2 → 1/2 | 1 → 0 | 30,70 ms | 30,70 ms |

Test vytvoril tri požiadavky a pri každej vybral zamestnanca cez udalosti tlačidiel v hre. Čas meral od vyvolania výberu po koniec prvej vykreslenej snímky so správnym údajom. Pri rade kontroloval aj meno obsluhy a skrytie počítadla pri nule. Oba údaje sa vždy zmenili v tej istej snímke. Ide o jeden beh v editore bez merania fyzického dotyku či oneskorenia displeja.

## Ako meranie zopakovať

1. V Unity otvor scénu StarterIsland mimo režimu Play a zobraz kartu Game.
2. Vyber **Tools → Tropical Resort → NFR-05 - Overiť kapacitu a rad**. Test preskočí načítanie aj ukladanie hry.
3. Nechaj kartu Game viditeľnú. V Console vyhľadaj NFR-05 a skontroluj časy a výsledok PASS 3/3.
4. Zastav režim Play.
