# NFR-28: Ako pridať nový obsah bez zmeny kódu

Všetko sa robí v Unity editore, žiadny skript netreba upravovať.

| Čo pridať | Kde | Postup |
|---|---|---|
| **Nový hosť** | `Assets/Resources/Config/GameContent.asset` → **Guests** | Pridaj riadok (+). Vyplň `id`, `model` (3D model hosťa), `rig` (`Rigs/<Meno>.rig.txt`) a `weight` (1 = bežne, 2 = dvakrát častejšie, 0 = vypnutý). Portrét do zoznamu požiadaviek: `Assets/Resources/UI/Guests/guest_<meno modelu>.png`. |
| **Nová vylepšovateľná budova** (ako Hotel / Reštaurácia / Bar) | `GameContent.asset` → **Buildings** | Pridaj riadok: `label` (interný názov, napr. `Cafe`), `nameSk`, `nameSkAccusative`, `nameEn`, `iconResource` (napr. `UI/Icons/building_bar`), `levels` (modely L1, L2, L3 …), `upgradeCoins` a `upgradeEnergy` (ceny vylepšení). Model úrovne L1 polož do scény StarterIsland – budova sa na ostrove nájde podľa mena modelu. |
| **Nová budova, ktorá sa najprv postaví** (ako Bazén / Wellness) | Scéna StarterIsland | Create Empty na mieste budovy → Add Component **CustomBuildSpot** → v Inspectore nastav `Label`, názov, od akej úrovne hotela sa dá postaviť, ceny, modely úrovní a ikonku. |
| **Nový VIP hosť** | `Assets/Resources/VIP/VipCatalog.asset` → **Personalities** | Pridaj riadok: `id` (jedinečné), meno, profesia, popis, vzácnosť, cena pozvania, potrebná hodnota rezortu, požiadavky na budovy, násobiteľ odmien, portrét, model a rig. Priania VIP sa vytvoria automaticky. |

## Kontrola

**Tools → Tropical Resort → Obsah hry → Skontrolovať obsah** vypíše do Console chyby a upozornenia
(chýbajúci model, cena, portrét, ikonka, duplicitné id, budova, ktorá nie je v scéne …).

## Dôležité

- Budovy **Hotel**, **Restaurant** a **Bar** musia v konfigurácii ostať – podľa nich sa počíta úroveň rezortu (veľkosť vlny).
- `label` budovy a `id` VIP sa ukladajú do uloženej hry – po vydaní ich nemeň.
- Keď `GameContent.asset` chýba alebo je zoznam prázdny, hra použije pôvodné hodnoty zo scény.
- Znova vytvoriť konfiguráciu podľa scény: **Tools → Tropical Resort → Obsah hry → Vytvoriť konfiguráciu zo scény**.
- Personál a požiadavky hostí majú zatiaľ len Hotel, Reštaurácia, Bar, Bazén a Wellness. Nová budova sa dá stavať a vylepšovať, ale nemá vlastný personál.
