# Paddock Master

Paddock Master is a single-player motorsport team management game that runs
in your terminal. You run a racing team season after season: sign drivers,
hire staff, develop the car and keep the money flowing, then run practice,
qualifying and the race yourself from a live pit wall. Each season the board
sets a constructors target; miss it two seasons in a row and you are out.

The simulation is deterministic: the same seed and the same commands always
give the same races and the same season.

```text
╔══════════════════════════════════════════════════════════════════════════════╗
║ PADDOCK MASTER · TEAM HQ                       Northstar Racing · R9 545 500 ║
║ ──────────────────────────────────────────────────────────────────────────── ║
║  ┏━ NEXT EVENT ━━━━━━━━━━━━━━━━━━━━━━━━━━━━┓ ┌─ BUDGET ────────────────────┐ ║
║  ┃ ROUND 4 OF 10 · SUZUKA · JAPAN  27 LAPS ┃ │ R9 545 500                  │ ║
║  ┃ Esses and 130R; high-speed ha… Dry race ┃ │ Net/race    - R 151k        │ ║
║  ┃ □ PRACTICE  □ QUALI  □ RACE             ┃ │ Money lasts 63 races        │ ║
║  ┃ Car needs HIGH-SPEED  DOWNFORCE  GRIP   ┃ │ Sponsors    ✓ all paid      │ ║
║  ┗━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━┛ └─────────────────────────────┘ ║
║  RACES SIL DNF  MNZ P11  SPA P9  [SUZ]  AUS  INT  BCN  MTL  MEL  BHR         ║
║  CHAMPIONSHIP  Nakamura P11 (2) · Hassan P20 (0)   constructors P6 (2)       ║
║ ──────────────────────────────────────────────────────────────────────────── ║
║   ▶ PRACTICE · Suzuka · laps build setup, learn the tyres           ENTER    ║
║   SEASON             TEAM               CAR                OFFICE            ║
║    Sim practice       Team view          Car & parts        Race length      ║
║    Race summary       Driver market      Facilities         Help             ║
║    Tutorial race      Staff              Circuit guide      Tutorial         ║
║                       Staff market       Car setup          Save game        ║
║                       Rival teams                           Exit             ║
║                                                                              ║
║ ARROWS move  ENTER select  ? help                                            ║
║ NEWS ▸ R3 TEAM Amelie Silva leaves for Granite Racing; they pay 30k   ◆   R3 ║
╚══════════════════════════════════════════════════════════════════════════════╝
```

*Team HQ three races into a season. The game draws everything in amber on
black; the screens in this README are its own output with the colour taken
out.*

## Getting started

For a guided tour of the architecture, data flow, testing strategy, and suggested
first contributions, read the [Paddock Master Learning Guide](docs/learning-guide.md).

### System requirements

- **Operating system:** Windows or Linux, 64-bit (x64). macOS should work
  through `run.sh`, but it isn't tested.
- **.NET:** the .NET 8 SDK or newer.
- **Terminal:** at least 80 columns by 24 rows, with ANSI colour. Windows
  Terminal and most Linux and macOS terminals work. One that shows sixel
  images draws the race in real pixels; see [The pit wall](#the-pit-wall).

### Run on Windows

From the repository root, in Command Prompt or PowerShell:

```powershell
.\run.cmd
```

### Run on Linux or macOS

From the repository root:

```bash
./run.sh
```

### Startup options

Put options after the script name, for example `./run.sh --ascii`:

| Option | Effect |
|---|---|
| `--no-color` | Turn colour off |
| `--ascii` | Draw the race screens with plain ASCII characters |
| `--saves <folder>` | Keep careers in another folder. Tutorial progress and crash logs go beside it |

### Your first career

The game opens on the title screen. Choose **Start** and type a team name to
begin a new career, **Load** to pick a saved career, or **Continue** to pick
up the most recent one. Press any key to skip the lights-out intro.

A new career starts with a short tutorial: Team HQ, the car, the staff, and a
rehearsal race weekend that doesn't count. Press Esc at Team HQ to skip it;
**Office ▸ Tutorial** plays it again later.

### Saved games

Each career is saved in its own slot, named after the team, in
`%APPDATA%\PaddockMaster\saves` on Windows (`~/.config/PaddockMaster/saves` on
Linux and macOS). The game saves when you choose **Save game** and autosaves
after every race. Choosing **Exit** asks whether to save if anything has
changed since the last save, then returns to the title screen.

To delete a career, choose **Load**, highlight it and press **D** (or
**Delete**), then **Y** to confirm. This removes the save, its backup and its
tutorial progress, and can't be undone. Damaged saves can be deleted the same
way.

A save is written in full before it replaces the old one, so a crash or power
cut while saving never damages a career. The save before the latest one is
kept beside it as `<team>.json.bak`.

If the game hits an error it can't recover from, it puts any unsaved progress
in a new slot, `<team> (recovered)`, and leaves your last save untouched. It
also writes a crash report to the `logs` folder next to `saves`.

### Run with .NET directly

```powershell
dotnet run --project src/PaddockMaster.Cli/PaddockMaster.Cli.csproj
dotnet run --project src/PaddockMaster.Harness/PaddockMaster.Harness.csproj
dotnet test PaddockMaster.sln
```

`dotnet test` also runs the acceptance tests, which take under a minute. They
start the real game in a terminal nobody sees, read its screen and press keys:
a new career through its first weekend, and the last race into the next season.
They run on Windows and Linux and use their own folder, never your careers. To
run only those:

```powershell
dotnet test tests/PaddockMaster.AcceptanceTests
```

## A look at the game

These are the game's real screens at 80x24, three races into a career. Track
maps and the car are drawn with braille characters. If a border looks out of
line here, it's the font your browser uses for braille; in a terminal they
line up.

### Title screen

<details>
<summary>Show the title screen</summary>

```text
╔══════════════════════════════════════════════════════════════════════════════╗
║            ____       _      ____    ____     ___     ____   _  __           ║
║           |  _ \     / \    |  _ \  |  _ \   / _ \   / ___| | |/ /           ║
║           | |_) |   / _ \   | | | | | | | | | | | | | |     | ' /            ║
║           |  __/   / ___ \  | |_| | | |_| | | |_| | | |___  | . \            ║
║           |_|     /_/   \_\ |____/  |____/   \___/   \____| |_|\_\           ║
║                                                                              ║
║                            M   A   S   T   E   R                             ║
║                                                                              ║
║                       ████   ████   ████   ████   ████                       ║
║                       ████   ████   ████   ████   ████                       ║
║                          LIGHTS OUT AND AWAY WE GO                           ║
║                                                                              ║
║                                  > CONTINUE                                  ║
║                                    START                                     ║
║                                    LOAD                                      ║
║                                    EXIT                                      ║
║                                                                              ║
║                     VERSION 0.5.0   ·   UP/DOWN + ENTER                      ║
║                                                                              ║
║                                                                              ║
║                                                                              ║
║                                                                              ║
╚══════════════════════════════════════════════════════════════════════════════╝
```

</details>

### Team view

Eight tabs: Drivers, Car, Facilities, Finances, Sponsors, Standings, Calendar
and History. Left/Right or `1`-`8` switch between them.

The **Car** tab ranks your car against the field in each area, lists the
circuits that suit it, and passes on the upgrades your staff and drivers ask
for.

<details>
<summary>Show the Car tab</summary>

```text
╔══════════════════════════════════════════════════════════════════════════════╗
║ PADDOCK MASTER · TEAM VIEW                     Northstar Racing · R9 545 500 ║
║  ◀ DRIVERS  CAR  FACILITIES FINANCES SPONSORS STANDINGS CALENDAR HISTORY ▶   ║
║ ──────────────────────────────────────────────────────────────────────────── ║
║ CAR PROFILE · NR-01       vs avg rank     │ BEST TRACKS FOR THIS CAR     fit ║
║ Straights    ▄▄▄▄▄▄▁▁▁▁ 63   -7    8th    │ SUZ ▄▄▄▄▄▄▄▁▁▁  65 Rd 4 · now    ║
║ Fast corners ▄▄▄▄▄▄▄▁▁▁ 68   -2    6th    │ SIL ▄▄▄▄▄▄▁▁▁▁  64 Rd 1 · P18    ║
║ Slow corners ▄▄▄▄▄▄▁▁▁▁ 62   -8    9th    │ BCN ▄▄▄▄▄▄▁▁▁▁  61 Rd 7 · mixed  ║
║ Braking      ▄▄▄▄▄▄▁▁▁▁ 59  -10    10th   │ SPA ▄▄▄▄▄▄▁▁▁▁  59 Rd 3 · P9     ║
║ Tyre care    ▄▄▄▄▄▄▄▁▁▁ 66   -4    8th    │ INT ▄▄▄▄▄▄▁▁▁▁  59 Rd 6 · mixed  ║
║ Reliability  ▄▄▄▄▄▄▄▁▁▁ 71   -2    6th    │ MEL ▄▄▄▄▄▄▁▁▁▁  59 Rd 9 · slow   ║
║ STRONG  nothing stands out                │ MNZ ▄▄▄▄▄▄▁▁▁▁  58 Rd 2 · P11    ║
║ WEAK    braking, slow corners             │ AUS ▄▄▄▄▄▄▁▁▁▁  57 Rd 5 · heat   ║
║ NEEDS   stronger brakes, front-end grip   │ BHR ▄▄▄▄▄▁▁▁▁▁  53 Rd10 · mixed  ║
║                                           │ MTL ▄▄▄▄▄▁▁▁▁▁  47 Rd 8 · power  ║
║ ─ SUGGESTED UPGRADES · staff and drivers ─┴───────────────────────────────── ║
║ ▸ Grant · TD      Brakes v2a     Braking cost 0.10s a lap    braking +3      ║
║   Brandt · aero   Front wing v2a Fast turns cost 0.03s a lap fast corners +2 ║
║   Hassan · #1     Brakes v2a     "Locking up into hairpins"  braking +3      ║
║   Nakamura · #2   Suspension v2a "No front end in hairpins"  slow corners +2 ║
║ Grant, Hassan and Diaz all ask for Brakes v2a: R 450k, 3 races.              ║
║ LEFT/RIGHT or 1-8 tab  UP/DOWN pick  ENTER develop  P parts  ESC back        ║
╚══════════════════════════════════════════════════════════════════════════════╝
```

</details>

The **Facilities** tab shows what each level of the factory and the wind tunnel
gives and costs. In a window of 160x51 or more it also draws the building: what
is built is solid, the level you can buy next is outlined in green, and the rest
is dotted. Smaller windows shrink the picture, and 80x24 shows the levels as
text.

The **Calendar** tab lists every round with your results, beside a map of the
selected circuit. A window of 108 columns or more adds how well each circuit
suits your car, what it asks for, the part that could still be ready in time,
and your record there.

<details>
<summary>Show the Calendar tab</summary>

```text
╔══════════════════════════════════════════════════════════════════════════════╗
║ PADDOCK MASTER · TEAM VIEW                     Northstar Racing · R9 545 500 ║
║  ◀ DRIVERS CAR FACILITIES FINANCES SPONSORS STANDINGS  CALENDAR  HISTORY ▶   ║
║ ──────────────────────────────────────────────────────────────────────────── ║
║  SEASON                             2 PTS ┌─ R1 SILVERSTONE ───────────────┐ ║
║  RND     CIRCUIT           YOU        PTS │             ⣀⡤⠤⠴▮⠒⠒⢲⡀          │ ║
║  R1  SIL Silverstone       DNF DNF      0 │            ⡼⣡⢤⡀     ⢧          │ ║
║  R2  MNZ Monza             P11 P15      0 │            ⠓⠃ ⠈⠳⣄   ⢸          │ ║
║  R3  SPA Spa               P9 P15       2 │                 ⠈⠳⣄ ⠸⡄         │ ║
║  R4  SUZ Suzuka            NEXT           │                  ⣀⣈⢳⢀⠇         │ ║
║  R5  AUS Austin                           │             ⣠⠤⠤⠤⠞⠁⠘⠋⠈⣧         │ ║
║  R6  INT Interlagos                       │           ⢠⠞⠁      ⢠⠞⠁         │ ║
║  R7  BCN Barcelona                        │          ⡴⠋       ⣰⠋           │ ║
║  R8  MTL Montreal                         │         ⠘⣇⣀⡀     ⣰⠃            │ ║
║  R9  MEL Melbourne                        │           ⠁⠙⣄   ⡰⠃             │ ║
║  R10 BHR Bahrain                          │             ⠈⢧⣀⡼⠁              │ ║
║                                           │ UK · 5.9 km · 26 laps          │ ║
║                                           │ Winner Lina Laurent            │ ║
║                                           │ You    DNF DNF · 0 pts         │ ║
║                                           └────────────────────────────────┘ ║
║                                                                              ║
║ LEFT/RIGHT or 1-8 tab  UP/DOWN round  ENTER race summary  ESC back           ║
╚══════════════════════════════════════════════════════════════════════════════╝
```

</details>

<details>
<summary>Show the Standings tab</summary>

```text
╔══════════════════════════════════════════════════════════════════════════════╗
║ PADDOCK MASTER · TEAM VIEW                     Northstar Racing · R9 545 500 ║
║  ◀ DRIVERS CAR FACILITIES FINANCES SPONSORS  STANDINGS  CALENDAR HISTORY ▶   ║
║ ──────────────────────────────────────────────────────────────────────────── ║
║    # DRIVER        TEAM            PTS  GAP │   # CONSTRUCTOR      PTS   GAP ║
║    1 Lina Laurent  Granite Racing   68    - │   1 Granite Racing   129     - ║
║    2 Niko Berg     Granite Racing   61   -7 │   2 Jupiter GP        63   -66 ║
║    3 Ruben Laurent Jupiter GP       37  -31 │   3 Comet Grand Pr…   48   -81 ║
║    4 Elias Tanaka  Comet Grand Pr…  26  -42 │   4 Eclipse Motors…   33   -96 ║
║    5 Sofia Okafor  Jupiter GP       26  -42 │   5 Bluebird Racing   28  -101 ║
║    6 Luca Costa    Comet Grand Pr…  22  -46 │   6 Northstar Raci…    2  -127 ║
║    7 Niko Costa    Eclipse Motors…  22  -46 │   7 Apex Motorsport    0  -129 ║
║    8 Quinn Foster  Bluebird Racing  21  -47 │   8 Dynamic Racing     0  -129 ║
║    9 Lina Tanaka   Eclipse Motors…  11  -57 │   9 Helix Motorspo…    0  -129 ║
║   10 Zara Costa    Bluebird Racing   7  -61 │  10 Kestrel Racing     0  -129 ║
║   11 Kai Nakamura  Northstar Raci…   2  -66 │                                ║
║   12 Daniel Costa  Apex Motorsport   0  -68 │                                ║
║   13 Sofia Berg    Apex Motorsport   0  -68 │                                ║
║    …                                        │                                ║
║   20 Idris Hassan  Northstar Raci…   0  -68 │                                ║
║ Kai Nakamura is 5 points behind Zara Costa for P10.                          ║
║ LEFT/RIGHT or 1-8 tab  ESC back                                              ║
╚══════════════════════════════════════════════════════════════════════════════╝
```

</details>

The **Finances** tab shows what a race earns and costs on average this season,
and the latest payments. A window of 108 columns or more adds a chart of the
balance after each round with where it is heading, what the balance could buy
and the money still to come.

<details>
<summary>Show the Finances tab</summary>

```text
╔══════════════════════════════════════════════════════════════════════════════╗
║ PADDOCK MASTER · TEAM VIEW                     Northstar Racing · R9 545 500 ║
║  ◀ DRIVERS CAR FACILITIES  FINANCES  SPONSORS STANDINGS CALENDAR HISTORY ▶   ║
║ ──────────────────────────────────────────────────────────────────────────── ║
║  BALANCE R 9,55M  RACES RUN 3  NET/RACE - R 151k  MONEY LASTS 63 races       ║
║                                                                              ║
║  ┌─ PER RACE average ──────────┐ ┌─ RECENT ────────────────────────────────┐ ║
║  │ INCOME                      │ │ Race operations - R3          - 330 000 │ ║
║  │ Prize money       + 333 000 │ │ Staff costs - R3              - 258 000 │ ║
║  │ Sponsor           + 250 000 │ │ Release fee: Amelie Silva …    + 30 000 │ ║
║  │ COSTS                       │ │ Prize money - Spa             + 438 000 │ ║
║  │ Race operations   - 295 333 │ │ Apex Industries objective …   + 750 000 │ ║
║  │ Staff             - 264 666 │ │ Kai Nakamura salary - Spa      - 90 000 │ ║
║  │ Driver salary     - 174 500 │ │ Idris Hassan salary - Spa      - 84 500 │ ║
║  │ NET               - 151 500 │ │ Race operations - R2          - 278 000 │ ║
║  └─────────────────────────────┘ │ Staff costs - R2              - 283 000 │ ║
║                                  │ Prize money - Monza           + 396 000 │ ║
║                                  └─────────────────────────────────────────┘ ║
║                                                                              ║
║                                                                              ║
║ You lose about R 151k a race; the biggest cost is race operations.           ║
║ LEFT/RIGHT or 1-8 tab  ESC back                                              ║
╚══════════════════════════════════════════════════════════════════════════════╝
```

</details>

### The markets

The staff market opens on all twelve roles, with your rating and the best
upgrade for each. The driver market lists every free agent, quickest first.

<details>
<summary>Show the staff market</summary>

```text
╔══════════════════════════════════════════════════════════════════════════════╗
║ PADDOCK MASTER · STAFF MARKET                  Northstar Racing · R9 545 500 ║
║  WHO COULD MAKE THE TEAM BETTER                              BUDGET R 9,55M  ║
║ ──────────────────────────────────────────────────────────────────────────── ║
║  ROLE                 YOURS   BEST UPGRADE     RATING   WANTS     PAY NOW    ║
║  Technical Director   75      Greta Kowalski   ~85 +10  R 26k     R 60k      ║
║  Chief Aerodynamicist 81      Aisha Kowalski   ~87 +6   R 35k     R 128k     ║
║  Vehicle Dynamics     82      none better                                    ║
║  Powertrain           81      Amelie Novak     ~90 +9   R 36k     R 162k     ║
║  Race Engineer        75/76   Tomas Moreau     ~87 +12  R 35k     R 50k      ║
║  Head of Strategy     79      Jonas Achebe     ~86 +7   R 30k     R 53k      ║
║  Pit Crew Chief       72      Kwame Rossi      ~88 +16  R 33k     R 134k     ║
║  Tyre Performance     79      Kwame Ferreira   ~90 +11  R 36k     R 186k     ║
║  Sporting Director    69      Mei Ivanova      ~88 +19  R 35k     R 81k      ║
║  Chief Mechanic       83      Arjun Brandt     ~89 +6   R 34k     R 208k     ║
║  Team Operations      vacant  Marta Ncube      ~78 +48  R 27k     R 90k      ║
║  HR & Recruitment     70      Fatima Okoro     ~85 +15  R 30k     R 141k     ║
║                                                                              ║
║  Wants is per race. Pay now is release fee plus your person's severance.     ║
║  A rating with ~ is a scouted guess: a better HR manager makes it exact.     ║
║                                                                              ║
║ UP/DOWN role  ENTER candidates  ESC back                                     ║
╚══════════════════════════════════════════════════════════════════════════════╝
```

</details>

<details>
<summary>Show the driver market</summary>

```text
╔══════════════════════════════════════════════════════════════════════════════╗
║ PADDOCK MASTER · DRIVER MARKET                 Northstar Racing · R9 545 500 ║
║  DRIVER MARKET · 18 FREE AGENTS                                   SEATS 2/2  ║
║ ──────────────────────────────────────────────────────────────────────────── ║
║  NAME             PACE POTENTIAL WANTS       ┌─ FREE AGENT ────────────────┐ ║
║  Mateo Rossi      67   63-82     R 83k       │ ▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀ Mateo      │ ║
║  Priya Shah       67   63-82     R 83k       │ ▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀ Rossi      │ ║
║  Ruben Rossi      66   62-78     R 83k       │ ▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀            │ ║
║  Jade Laurent     64   60-79     R 82k       │ ▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀ PACE 67    │ ║
║  Sofia Costa      64   60-76     R 82k       │ ▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀ POTENTIAL  │ ║
║  Leila Novak      62   58-77     R 81k       │ ▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀ 63-82      │ ║
║  Andre Laurent    59   55-71     R 79k       │ ▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀ R 83k      │ ║
║  Sofia Rossi      59   55-71     R 79k       │ ▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀ / race     │ ║
║  Carla Reyes      56   52-71     R 78k       │                             │ ║
║  Andre Walker     55   51-67     R 77k       │ vs Idris Hassan: -2 pace    │ ║
║  Sara Kovacs      52   48-67     R 76k       │ vs Kai Nakamura: -13 pace   │ ║
║  Nia Mensah       51   47-66     R 75k       │ Seats full: release first   │ ║
║  Gabriel Silva    50   46-65     R 75k       └─────────────────────────────┘ ║
║  Alex Mercer      47   43-62     R 73k                                       ║
║  ▼ 4 more                                                                    ║
║ Your seats are full: release a driver first (Team view, then ENTER).         ║
║ UP/DOWN driver  ENTER make an offer  ESC back                                ║
╚══════════════════════════════════════════════════════════════════════════════╝
```

</details>

### Car & parts

Condition, risk and races left for each of the nine parts, an x-ray of the
car, and two development slots for new parts.

<details>
<summary>Show Car & parts</summary>

```text
╔══════════════════════════════════════════════════════════════════════════════╗
║ PADDOCK MASTER · CAR & PARTS                   Northstar Racing · R9 545 500 ║
║ PART      SPEC CONDITION     LEFT  RISK  │ POWER UNIT v1 · 4 races left      ║
║ Power unit v1  ▄▄▄▄▄▄▁▁▁▁  58%   4  low  │                   ⢀⣀⡀             ║
║ Gearbox    v1  ▄▄▄▄▄▄▄▁▁▁  68%   4  low  │               ⢀⣀⣀⣀⣼⣿⣷⡤⣄⣀⣀   ⡖⠒⠒⠒⢲ ║
║ Front wing v1  ▄▄▄▄▄▄▄▁▁▁  74%   7  low  │      ⣰⣲⣶⣦⡤⠴⠒⠒⠒⠟⠚⠓⠓⠛⠛⢻⣿⣿⣿⣿⣯⡓⣶⣺⣶⣶⣤⣼ ║
║ Rear wing  v1  ▄▄▄▄▄▄▄▄▁▁  75%   8  low  │  ⡖⠒⠚⡟⣽⣐⣗⣗⣧⣤⣤⣤⣤⣤⣤⣤⣤⣤⣤⣬⣭⣭⣭⣭⣽⣟⣿⣽⣇⣿⣟⣻ ║
║ Floor      v1  ▄▄▄▄▄▄▄▄▁▁  78%  10  low  │ ⠉⠉⠉⠉⠉⠈⠚⠛⠋⠉⠉⠉⠉⠉⠉⠉⠉⠉⠉⠉⠉⠉⠉⠉⠉⠉⠉⠉⠚⠓⠋   ║
║ Suspension v1  ▄▄▄▄▄▄▄▁▁▁  68%   5  low  │ PERFORMANCE          ▸ key at SUZ ║
║ Brakes     v1  ▄▄▄▄▄▄▄▁▁▁  69%   4  low  │ POWER   60 ▄▄▄▄▄▄▁▁▁▁             ║
║ Cooling    v1  ▄▄▄▄▄▄▄▄▁▁  78%   8  low  │ AERO    70 ▄▄▄▄▄▄▄▁▁▁ ▸           ║
║ ERS        v1  ▄▄▄▄▄▄▄▁▁▁  65%   5  low  │ CHASSIS 62 ▄▄▄▄▄▄▁▁▁▁ ▸           ║
║                                          │ RELIAB  71 ▄▄▄▄▄▄▄▁▁▁             ║
║ ─────────────────────────────────────────┴────────────────────────────────── ║
║ IN DEVELOPMENT                                                     SLOTS 0/2 ║
║ free slot   start a project to use it                                        ║
║ free slot   start a project to use it                                        ║
║ ──────────────────────────────────────────────────────────────────────────── ║
║  ▶ START PROJECT    Replace (R)   Part detail (D)   Back                     ║
║                                                                              ║
║                                                                              ║
║ ARROWS move  ENTER select  R replace  D detail  ESC back                     ║
╚══════════════════════════════════════════════════════════════════════════════╝
```

</details>

### Qualifying

Practice and qualifying run live on the same map screen as the race. You send each car out
with `run`, set its pace with `+` and `-`, and watch the laps come in; the red drop zone
shows who is out of Q1 and Q2. In practice the drivers say what is wrong with the car, and
`setup` works on it. The circuit is the same picture as in the race, and `F3` moves
the camera beside your selected car while it is out. This is qualifying at 80x24 with
the flat map; a larger terminal, or one that shows images, has the picture (see
[The pit wall](#the-pit-wall)).

<details>
<summary>Show qualifying</summary>

```text
Q1 [######----]   7:12 LEFT  SPEED 1x  ● GREEN   TRACK 35°C · DRY · RAIN NONE
╭─MAP · SILVERSTONE────────────────────╮╭─TIMING · Q1──────────────────────────╮
│                ⣠⠤⠤⠤▮⠒⠒⠲⣄             ││   P DRIVER           BEST    GAP STA │
│              ⢀⡞⣡⣄⡀     ⢸⡀            ││   1 Lina Laurent 1:27.238   POLE GAR │
│              ⠸⠤⠇ ⠙⢦⡀    ⡇            ││   2 Lina Tanaka  1:27.801 +0.563 GAR │
│            STOWE   ⠙⢦⡀  ⡇            ││ ►12 Idris Hassan 1:29.527 +2.289 PSH │
│                      ⠈⠳⡄⢸            ││ ►14 Kai Nakamura 1:29.632 +2.394 GAR │
│          COPSE     ⣠1⠻⣤⠇⢾            ││  15 Zara Moreau  1:29.869 +2.631 OUT │
│               ⣰⠋⠉⠉⠉⠁   ⢀⣨⠇           ││ ── DROP ZONE · P16-P20 OUT ───────── │
│             ⢠⠞⠁       ⢠⠏             ││  16 Sofia Rossi  1:30.073 +2.835 GAR │
│            ⡴⠋        ⣰⠋              ││ S1 -0.270  S2 -0.405  S3 ...         │
│            ⠳⣤⢤⡀     ⣰⠃               ││ PREDICTED 1:29.014 → P10             │
│    LUFFIELD   ⠳⣄   ⡰⠃                ││ CUT FOR Q2  P15 1:29.869             │
│                ⠈⢧⣀⡼⠁                 ││ NEW TYRES S2 M2 H2 I3 W2 +2 used     │
│ 1 2 you ● lap ○ out/in  GARAGE 16    ││ TRACK  rubbering in, -0.2s a lap     │
╰──────────────────────────────────────╯╰──────────────────────────────────────╯
╭─YOUR CARS────────────────────────────────────────────────────────────────────╮
│ 1 I. HASSAN    P12 1:29.527 S  0L █████  4kg STD  PUSH LAP S2 -0.405 for P10 │
│ 2 K. NAKAMURA  P14 1:29.632 -             -- STD  IN GARAGE                  │
╰──────────────────────────────────────────────────────────────────────────────╯
╭──────────────────────────────────────────────────────────────────────────────╮
│ CAR 1 > _  ? help  1/2 car  run soft  abort lap  box  +/- pace  Space pause  │
╰──────────────────────────────────────────────────────────────────────────────╯
```

</details>

### The pit wall

The race runs live, a sector at a time. You type commands to call pit stops,
change pace, battery and fuel mix, and answer your drivers on the radio.

The race opens on the map: the circuit with every car on it and your two cars
below it, and on the right the timing, with strategy and the radio below. The
circuit is a model seen from a corner, with kerbs, stands and trees, and `F3`
moves the camera beside your selected car (at 1x and 2x) and back. From
126x44 the battles and the weather are on this screen too.

The picture is in real pixels where the terminal can show images:

- **Windows Terminal** 1.22 or newer: nothing to set.
- **VS Code:** open Settings, search for `terminal.integrated.enableImages`,
  tick it, and open a new terminal.

Any other terminal with 256 colours gets a coarser picture in coloured blocks.
Small windows without images, `--ascii` and `--no-color` show the flat map.
This is the flat map at 80x24:

```text
LAP 14/20 S2 [#######---]  00:20:24  SPEED 1x  ● GREEN
╭─MAP · SUZUKA─────────────────────────────────╮╭─TIMING · 6 OF 20─────────────╮
│  ⢀⣀⣀                                         ││   P DRIVER          GAP TYR  │
│ ⢰⠋ ⠈⢳⡀   HAIRPIN                             ││   1 Lina Laurent LEADER M13  │
│ ⠈⠳⣄  ⢳⡀         ⢠⢶⠄                          ││   9 Niko Costa    +18.2 M13  │
│   ⠈⠙⠦⣄⠳⣄⡀      ⣠⠋⡞        ⢀⡀⣀⡠•⣀             ││ ►10 Kai Nakamura  +19.4 M13  │
│       ⠉⠒⠯⢷⣲⠤⠤⠖⠚⠁ ⢧      ⣠⠞⢉•⣁•  ⠙•⡀          ││  11 Oscar Berg    +21.4 M13  │
│           ⠈⠉⠓⠲⠤⣄⣀⢸   ⢀⡤••⠚⠉ ⠈⠉⠓⣆  ⠹⣄         ││ ►12 Idris Hassan  +22.7 M13  │
│                 ⠈⠉⣗⠒⠋⠉⣠⠞⠁      •   ⠈⠳▮       ││  13 Ruben Okafor  +23.6 M13  │
│                   ⠈⠉⠉⠉⠁       •⡇     ⠙•⡀     │╰──────────────────────────────╯
│              DEGNER            ⠈⠑••⡄   ⠹⣄    │╭─STRATEGY─────────────────────╮
│                          S CURVES  ⢹⡀   ⠈••  ││ WINDOW No stop  NEXT -       │
│                                     ⠉⠙⠒•  •• ││ PIT NOW +2.6s  REJOIN P20    │
│                                        ⠈2⡀ 1 │╰──────────────────────────────╯
│                                          ⠙•⠁ │╭─RADIO · radio <n>────────────╮
│ 1 2 you  • field  SC safety car              ││ L0 ENG > Idris ... [reply]   │
╰──────────────────────────────────────────────╯│ Stay out; the best one-stop  │
╭─YOUR CARS────────────────────────────────────╮│ plan is 0.8s slower. Best…   │
│ 1 I. HASSAN   P12 ▲3 M 13L ██░░░ 62kg STD    ││ 1 Set Push pace              │
│ 2 K. NAKAMURA P10 ▲1 M 13L ██░░░ 62kg STD    ││ 2 Stay out                   │
╰──────────────────────────────────────────────╯╰──────────────────────────────╯
╭──────────────────────────────────────────────────────────────────────────────╮
│ > pit in 3 hard    ? help  1/2 car  +/- pace  Space pause  pit now hard      │
╰──────────────────────────────────────────────────────────────────────────────╯
```

<details>
<summary>Show the map on a bigger terminal (140x42)</summary>

```text
PADDOCK MASTER · PIT WALL  LAP 14/20 S2 [#######---]  00:20:24  SPEED 1x  ● GREEN  AIR 24.0° TRK 38.0° RAIN 9%  RACING  PIT LANE OPEN
╭─MAP · SUZUKA─────────────────────────────────────────────────────────────────────────────╮╭─TIMING───────────────────────────────────────╮
│                                                                                          ││   P DRIVER           GAP TYR                 │
│                                                                                          ││   1 Lina Laurent  LEADER M13                 │
│                                                                                          ││   2 Niko Berg       +1.3 M13                 │
│    SPOON                                                                                 ││   3 Ruben Laurent   +4.6 M13                 │
│  ⡤⠖⠋⠉⠉⠙⠲⡄                                                                                ││   4 Zara Costa      +7.8 M13                 │
│ ⢰⠃      ⠹⡄                                                                               ││   5 Luca Costa      +9.4 M13                 │
│  ⢧⡀      ⠹⡀                       ⢀                                                      ││   6 Sofia Okafor   +11.6 M13                 │
│   ⠙⢦⡀     ⢳⡀             HAIRPIN ⣰⠋⣳                                                     ││   7 Elias Tanaka   +11.9 M13                 │
│     ⠈⠳⣄    ⠳⡄                   ⡼⠁⢠⠇                                                     ││   8 Quinn Foster   +12.1 M13                 │
│        ⠙⠲⣄⡀ ⠙⠦⣀               ⢀⠞  ⡞                      ⢀⣀⡤•⣀⣀                          ││   9 Niko Costa     +18.2 M13                 │
│           ⠉⠓⠦⣄⡈⠓⠦⢄⣀         ⣀⠴⠋   ⡇               ⢀⡠⠖⠒⠲•⠞⠉    ⠈⠙⠲⣄                       ││ ►10 Kai Nakamura   +19.4 M13                 │
│               ⠉⠑⠲⠤⣌⣉⠙⠒⠒⠒⠒⠒⠒⠚⠉⠁     ⢹             ⢀⡴⠋      CHICANE ⠈⠳⣄                     ││  11 Oscar Berg     +21.4 M13                 │
│                    ⠈⠙⠒⠦⢤⣀⡀        ⠸⡄          ⢀⡴⠋ ⢀⣠⠴⠒⠋⠉⠉⠓•⠤⣀      •⠳⡀                   ││ ►12 Idris Hassan   +22.7 M13                 │
│                          ⠉⠙⠒⠦⢤⣀⡀   ⡇        ⣠⠞⠁ ⢠•⠋          ⠙⢦      ⠙⢦⡀                 ││  13 Ruben Okafor   +23.6 M13                 │
│                                ⠉⠙⠒⠤⣽⣀  ⢀⣀⡤⠖⠋  ⢀•⠃             ⠈⡇       ⠱⣄                ││  14 Lina Tanaka    +24.4 M13                 │
│                                    ⠈⡇⠉⠉⠉     ⣠⠋               •⠁        ⠈⢣⡀              ││  15 Zara Moreau    +24.9 M13                 │
│                                     ⢹⣀⣀⣀⣀⣠⠤⠴⠚⠁               ⢠⠇           ▮⢦⡀            ││  16 Rafael Torres  +26.1 M13                 │
│                                  DEGNER                      •⡄             •⣄           ││  17 Daniel Costa   +29.6 M13                 │
│                                                               ⠙⠦⣄⣀⣀•         ⠈⢳⡀         ││  18 Elena Sato     +34.6 M13                 │
│                                                                    ⠉•⠳⣄        ⠙⢦        ││  19 Ruben Tanaka   +37.8 M13                 │
│                                                             S CURVES  ⠸⡄         ⠳⣄      ││  20 Sofia Berg     +40.0 M13                 │
│                                                                        ⢳          •⢣⡀    │╰──────────────────────────────────────────────╯
│                                                                        ⠈⠳⣄⣀⣀⡀       ⠙•   │╭─STRATEGY─────────────────────────────────────╮
│                                                                             ⠈⠙⢦⡀     •⠳⡄ ││ WINDOW No stop  NEXT -                       │
│                                                                                •⡄      • ││ PIT NOW +2.6s  REJOIN P20                    │
│                                                                                 ⠙2     1 ││ TRAFFIC Clear                                │
│                                                                                  ⠈⠧⣀ •⡼⠁ │╰──────────────────────────────────────────────╯
│                                                                                    ⠈⠉⠁   │╭─RADIO · radio <n>────────────────────────────╮
│                                                                                          ││ L0 ENG > Idris Hassan [reply]                │
│                                                                                          ││ Stay out; the best one-stop plan is 0.8s     │
│                                                                                          ││ slower. Best modeled pace: Push.             │
│ 1 2 you  • field  SC safety car                                                          ││ 1 Set Push pace                              │
╰──────────────────────────────────────────────────────────────────────────────────────────╯│ 2 Stay out                                   │
╭─YOUR CARS────────────────────────────────────────────────────────────────────────────────╮│ L0 ENG > Kai Nakamura [reply]                │
│ 1 I. HASSAN    P12 ▲3  M 13L ███░░░░░  FUEL 62.2kg  Neutral                              ││ Stay out; the best one-stop plan is 0.8s ... │
│ 2 K. NAKAMURA  P10 ▲1  M 13L ███░░░░░  FUEL 62.2kg  Neutral                              ││                                              │
╰──────────────────────────────────────────────────────────────────────────────────────────╯╰──────────────────────────────────────────────╯
╭──────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────╮
│ > pit in 3 hard    ? help  1/2 car  +/- pace  Space pause  pit now hard                                                                  │
╰──────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────╯
```

</details>

`F2` is the pit wall: every number behind the race on one screen. This is lap 9
at 120x40:

<details>
<summary>Show the pit wall (F2) during the race</summary>

```text
LAP 9/20 S2 [####------]  00:12:40  SPEED 1x  ● GREEN   F1 RACE ▸F2 WALL  SILVERSTONE · DRY · RAIN LIKELY FROM L16
╭─TIMING───────────────────────────────────────────────────╮╭─CARS─────────────────────────────────────────────────────╮
│   P DRIVER               GAP    INT TYR      LAST TREND  ││       ►CAR 1 · WHITFIELD  P13  CAR 2 · SATO  P9          │
│   1 Lina Laurent      LEADER        M  8 1:32.125 ▁▂▃▄▅█ ││ TYRES M 8L 37% worn            M 8L 37% worn             │
│   2 Zara Kovac          +6.3   +6.3 M  8 1:34.124 ▁▂▃▄▅█ ││ FUEL  76.4 kg · +43.4 spare    76.4 kg · +43.4 spare     │
│   3 Ruben Jensen        +7.2   +0.9 M  8 1:32.229 ▃▁▅▄█▄ ││ ERS   ████████ 100% Balanced   ████████ 100% Balanced    │
│   4 Rafael Fischer      +8.3   +1.0 M  8 1:32.726 █▅▄▄▁▂ ││ PACE  STD · last 1:32.285      STD · last 1:32.529       │
│   5 Lina Tanaka         +8.4   +0.1 M  8 1:33.182 █▇▃▃▃▁ ││ ORDER none                     none                      │
│   6 Lina Walker         +9.1   +0.7 M  8 1:31.541 ▁▂▅▆█▄ │╰──────────────────────────────────────────────────────────╯
│   7 Niko Berg          +10.4   +1.4 M  8 1:31.387 ▆▄█▁▂▁ │╭─STRATEGY · PLANS FOR CAR 1───────────────────────────────╮
│   8 Niko Rossi         +10.7   +0.3 M  8 1:33.397 █▅▆▃▁▃ ││ WINDOW No stop  PIT LOSS 19.5s  REJOIN P20               │
│  ►9 Liam Sato          +13.1   +2.4 M  8 1:32.529 ▇▁▂██▅ ││ DEG M +0.20s/lap  H +0.10s/lap                           │
│  10 Niko Okafor        +15.8   +2.7 M  8 1:34.657 ▄▁▄▂▁█ ││                                                          │
│  11 Niko Costa         +16.6   +0.8 M  8 1:34.519 ▁▅█▇▄▄ ││   PLAN                 1 5 ▼  15  FINISH                 │
│  12 Zara Jensen        +17.4   +0.8 M  8 1:34.030 ▃█▂▁▅▁ ││ A no stop, stay out    ░░░░██████ P12     +0.0s ★ pick   │
│ ►13 Jonas Whitfield    +18.3   +0.9 M  8 1:32.285 ▄█▃▃▆▁ ││ B 1 stop L16, inters   ░░░░███▼██ --     -39.5s if rain  │
│  14 Theo Kovac         +18.6   +0.3 M  8 1:34.819 ██▁▂▃▁ ││ C stop now, softs      ░░░░▼█████ P13     +2.5s          │
│  15 Pablo Hughes       +19.9   +1.4 M  8 1:33.773 ▄▅█▇▅▁ ││                                                          │
│  16 Emil Tanaka        +20.1   +0.2 M  8 1:33.967 ▁▁█▅▆▇ ││ UNDERCUT Jensen +2.3s  Kovac +9.0s  Costa -6.6s          │
│  17 Sven Jansen        +22.4   +2.3 M  8 1:34.804 ▁▂▄█▄▆ ││ ENGINEER Stay out to the flag: no stop wins time back.   │
│  18 Felix Duval        +23.6   +1.2 M  8 1:33.627 ▂█▄▃▇▁ ││ Rain likely from L16: be ready for inters.               │
│  19 Ruben Kovac        +28.5   +4.8 M  8 1:35.266 ▁▂▅▅▆█ ││                                                          │
│  20 Elias Berg         +31.8   +3.3 M  8 1:35.952 ▇▁▃▆▆█ ││                                                          │
╰──────────────────────────────────────────────────────────╯╰──────────────────────────────────────────────────────────╯
╭─TELEMETRY · CAR 1────────────────────────────────────────╮╭─BATTLE───────────────────────────────────────────────────╮
│ SPD 306 km/h  GEAR 7  THR 100%  BRK 0%  RPM 11.6k        ││ 1 P13 ◀ Kovac P14  0.28s  pass 63%  ▂█▆▇▁▁▂▁             │
│ 300 ⠴⠿⡄ ⣠⣴⠶⣀    ⢀⣠⣴⠶⠾⠟⠛⡄ ⢀⣤⢄    ⣠⠴⢆ ⢀⣠⡄    ⢀⣤⠴⠶⠚⡄    ⣠⡤⠶ ││   in passing range  tyres M 8L vs M 8L                   │
│ 200   ⠳⠋⠁  ⠉⡷⠛⢱⠔⠉    ┊ ⠸⠖⠁ ⠘⣄⠔⡴⠋  ⠈⠖⠉ ⠘⣄⢀⡰⠛⠁    ⢣⡴⣄⢠⠊    ││   pass chance by L11 ██████░░░░ 63%  ▶ defend            │
│ 100                  ┊      ⠁          ⠁⠉         ⠁⠁     ││                                                          │
│ DELTA +1.607 to best lap  S1 +1.61  S2 ..  S3 ..         ││ 2 P9 ▶ Rossi P8  2.38s  ▃▁▇▁▂██▅                         │
│ TYRES 88°C  BRAKES 124°C  ENGINE 93°C                    ││   not in passing range  tyres M 8L vs M 8L               │
╰──────────────────────────────────────────────────────────╯│   pass chance by L11 ░░░░░░░░░░ 0%  ▶ hold pace          │
╭─RADIO · 0 UNREAD · radio <n>─────────────────────────────╮╰──────────────────────────────────────────────────────────╯
│ L0 ENG > Jonas Whitfield [reply]                         │╭─WEATHER · RAIN FORECAST L9-L18───────────────────────────╮
│ Stay out; the best one-stop plan is 1.4s slower. Best m… ││ SURFACE dry · grip 1.00  rain in 8 laps                  │
│ 1 Set Push pace  2 Stay out                              ││ ADVICE Rain likely around L16.                           │
╰──────────────────────────────────────────────────────────╯╰──────────────────────────────────────────────────────────╯
╭──────────────────────────────────────────────────────────────────────────────────────────────────────────────────────╮
│ CAR 1 >   ? help  1/2 car  +/- pace  Space pause  pit now hard                                                       │
╰──────────────────────────────────────────────────────────────────────────────────────────────────────────────────────╯
```

</details>

Before the start it shows what is known on the grid instead of empty panels:

<details>
<summary>Show the pit wall on the grid</summary>

```text
LAP 0/20 GRID [----------]  00:00:00  SPEED 1x  ● GREEN   F1 RACE ▸F2 WALL  SILVERSTONE · DRY
╭─TIMING · STARTING GRID───────────────────────────────────╮╭─CARS─────────────────────────────────────────────────────╮
│   P DRIVER               TYR   NOTE             TEAM     ││       ►1 WHITFIELD GRID 12     CAR 2 · SATO  GRID 9      │
│   1 Lina Laurent         M new pole             ■ GRA    ││ TYRES M new                    M new                     │
│   2 Niko Berg            M new                  ■ GRA    ││ FUEL  100.0 kg · 35.3 laps     100.0 kg · 35.3 laps      │
│   3 Ruben Jensen         M new                  ■ JUN    ││ ERS   ████████ 100% Balanced   ████████ 100% Balanced    │
│   4 Rafael Fischer       M new                  ■ BOR    ││ PACE  STD                      STD                       │
│   5 Lina Walker          M new                  ■ ECH    ││ ORDER none                     none                      │
│   6 Zara Kovac           M new                  ■ JUN    │╰──────────────────────────────────────────────────────────╯
│   7 Lina Tanaka          M new                  ■ COR    │╭─STRATEGY · PLANS FOR CAR 1───────────────────────────────╮
│   8 Niko Costa           M new                  ■ COR    ││ WINDOW No stop  PIT LOSS 19.5s                           │
│  ►9 Liam Sato            M new                  ■ NOR    ││ DEG M +0.20s/lap  H +0.10s/lap                           │
│  10 Niko Okafor          M new                  ■ BOR    ││                                                          │
│  11 Niko Rossi           M new                  ■ ECH    ││   PLAN                 ▼ 5 10 15  FINISH                 │
│ ►12 Jonas Whitfield      M new                  ■ NOR    ││ A no stop, stay out    ██████████ P12-13  +0.0s ★ pick   │
│  13 Pablo Hughes         M new                  ■ DEL    ││ B 1 stop L11, softs    █████▼████ P12-14  +1.4s          │
│  14 Sven Jansen          M new                  ■ KES    ││ C 2 stops L7, L13      ███▼██▼███ P14-18 +12.3s risky    │
│  15 Theo Kovac           M new                  ■ KES    ││                                                          │
│  16 Felix Duval          M new                  ■ HEL    ││ Before the start, places are ranges and times estimates. │
│  17 Zara Jensen          M new                  ■ DEL    ││ ENGINEER Stay out to the flag: no stop wins time back.   │
│  18 Emil Tanaka          M new                  ■ APE    ││                                                          │
│  19 Ruben Kovac          M new                  ■ APE    ││                                                          │
│  20 Elias Berg           M new                  ■ HEL    ││                                                          │
╰──────────────────────────────────────────────────────────╯╰──────────────────────────────────────────────────────────╯
╭─TELEMETRY · CAR 1 · ON THE GRID──────────────────────────╮╭─BATTLE · THE START───────────────────────────────────────╮
│ ON THE GRID  SPD 0 km/h  GEAR N                          ││ 1 P12  ahead Rossi P11  on M                             │
│ 300 ⠚⠛⡄ ⣠⠴⠶⣀    ⢀⣤⠴⠶⠚⠛⠛⡄ ⢀⣤⢄    ⣠⠴⢆ ⢀⣠⡄    ⢀⣤⠴⠖⠛⡄    ⣠⡤⠶ ││ 2 P9  ahead Costa P8  on M                               │
│ 200 ┊ ⠑⠋   ⠁⠗⠑⢱⠔⠁      ⠸⠖⠁ ⠘⣄⠔⡴⠋  ⠈⠖⠉ ⠘⣄⢀⡰⠛⠁    ⢣⡴⣄⡤⠊    ││                                                          │
│ 100 ┊                       ⠁          ⠁⠉         ⠁      ││ Gaps show from lap 1, closing rates and pass chances ... │
│ DELTA starts once a lap is complete                      ││                                                          │
│ Temperatures show once the car is running.               ││                                                          │
╰──────────────────────────────────────────────────────────╯│                                                          │
╭─RADIO · 2 UNREAD · radio <n>─────────────────────────────╮╰──────────────────────────────────────────────────────────╯
│ L0 ENG > Jonas Whitfield [reply]                         │╭─WEATHER · RAIN FORECAST L1-L10───────────────────────────╮
│ Stay out; the best one-stop plan is 1.4s slower. Best m… ││ SURFACE dry · grip 1.00  rain 9%                         │
│ 1 Set Push pace  2 Stay out                              ││ ADVICE Dry. No rain expected.                            │
╰──────────────────────────────────────────────────────────╯╰──────────────────────────────────────────────────────────╯
╭──────────────────────────────────────────────────────────────────────────────────────────────────────────────────────╮
│ CAR 1 >   ? help  1/2 car  +/- pace  Space pause  pit now hard                                                       │
╰──────────────────────────────────────────────────────────────────────────────────────────────────────────────────────╯
```

</details>

### Race results

<details>
<summary>Show the results page</summary>

```text
╔══════════════════════════════════════════════════════════════════════════════╗
║ PADDOCK MASTER · RESULTS · SPA                 NORTHSTAR RACING · R7 028 500 ║
║ ╭──────┬───────────────┬────────────────────┬──────┬──────────┬─────╮        ║
║ │    P │ Driver        │ Team               │ Laps │ Status   │ Pts │        ║
║ ├──────┼───────────────┼────────────────────┼──────┼──────────┼─────┤        ║
║ │    1 │ Lina Laurent  │ Granite Racing     │   20 │ Finished │ +25 │        ║
║ │    2 │ Niko Berg     │ Granite Racing     │   20 │ Finished │ +18 │        ║
║ │    3 │ Ruben Laurent │ Jupiter GP         │   20 │ Finished │ +15 │        ║
║ │    4 │ Sofia Okafor  │ Jupiter GP         │   20 │ Finished │ +12 │        ║
║ │    5 │ Luca Costa    │ Comet Grand Prix   │   20 │ Finished │ +10 │        ║
║ │    6 │ Elias Tanaka  │ Comet Grand Prix   │   20 │ Finished │  +8 │        ║
║ │    7 │ Zara Costa    │ Bluebird Racing    │   20 │ Finished │  +6 │        ║
║ │    8 │ Niko Costa    │ Eclipse Motorsport │   20 │ Finished │  +4 │        ║
║ │  > 9 │ Kai Nakamura  │ Northstar Racing   │   20 │ Finished │  +2 │        ║
║ │   10 │ Quinn Foster  │ Bluebird Racing    │   20 │ Finished │  +1 │        ║
║ │   11 │ Lina Tanaka   │ Eclipse Motorsport │   20 │ Finished │   0 │        ║
║ │   12 │ Oscar Berg    │ Dynamic Racing     │   20 │ Finished │   0 │        ║
║ │   13 │ Rafael Torres │ Kestrel Racing     │   20 │ Finished │   0 │        ║
║ │   14 │ Zara Moreau   │ Dynamic Racing     │   20 │ Finished │   0 │        ║
║ │   15 │ Elena Sato    │ Helix Motorsport   │   20 │ Finished │   0 │        ║
║                                                                              ║
║ UP/DOWN scroll  ESC back  1-18/24                                            ║
╚══════════════════════════════════════════════════════════════════════════════╝
```

</details>

### In-game help

Help is one key away: `?` at Team HQ, and `?` or `help <topic>` in a race.

<details>
<summary>Show the help index</summary>

```text
╔══════════════════════════════════════════════════════════════════════════════╗
║ HELP                                                                         ║
║                                                                              ║
║  > Race keys                     help keys                                   ║
║    Tutorial race                 help tutorial                               ║
║    Race commands                 help commands                               ║
║    Pit stops                     help pit                                    ║
║    Weather and wet tyres         help weather                                ║
║    Race control and flags        help racecontrol                            ║
║    Pace modes                    help pace                                   ║
║    Battery and fuel mix          help battery                                ║
║    Team orders                   help orders                                 ║
║    Team radio                    help radio                                  ║
║    Practice and qualifying       help sessions                               ║
║    Speed, pause and skip         help speed                                  ║
║    The race screens              help screen                                 ║
║    Timing columns                help timing                                 ║
║    The CAR panel                 help car                                    ║
║    Strategy and the pit window   help strategy                               ║
║    Management screens            help management                             ║
║    Car parts and development     help parts                                  ║
║                                                                              ║
║ UP/DOWN choose  ENTER open  ESC close                                        ║
╚══════════════════════════════════════════════════════════════════════════════╝
```

</details>

## How to play

### Team HQ

Team HQ is the home screen. It runs in one fixed amber frame the size of your
terminal, redrawn in place so nothing scrolls away. The top shows the next
event, your budget, the calendar strip and the championship. When there is
money for three more races or fewer, the budget box says so in red. In a bigger
window there is also a map of the next track, your car and the tables.

Under them, the green bar is the next step of the season (set up the team,
start the season, practice, qualifying, the race, then the next round). The
rest of the menu keeps the same items in the same places all year. An item you
can't use yet is dimmed, and says why when you move to it:

| Group | Items |
|---|---|
| SEASON | The weekend one session at a time: practice, then qualifying, then the race sit on the green bar in turn, and beside it the team can run the same session for you (Sim practice, Sim qualifying). You cannot skip ahead. Also the tutorial race, Race summary once a race has been run, and after the last round, Season review and Next season |
| TEAM | Team view (drivers, car, money, sponsors, standings, calendar, history), Driver market, Staff, Staff market, Rival teams |
| CAR | Car & parts, Facilities, Circuit guide, and Car setup at a race weekend |
| OFFICE | Race length (20 laps, half distance or the official laps; half to begin with; a weekend that has begun keeps its laps), Help, Tutorial, Save game, Exit |

| Key | Action |
|---|---|
| Arrow keys | Move through the menu (Left/Right jump between columns) |
| Enter | Choose |
| `?` | Help |
| `C` / `S` / `V` / `G` / `R` | Car & parts, Staff, Team view, Circuit guide, Rival teams |
| Esc | Back, or jump to Exit on the home screen |

Only the column headings (SEASON, TEAM, CAR, OFFICE) are highlighted, in
bold light amber; every item under them is plain amber, and the one under
the cursor is lit black on amber. Choices and numbers (salary, contract length) are picked
inside the frame; Esc cancels. Results of each action appear on the status
line near the bottom, typed out like an old terminal.

**Team view** opens on the Drivers tab, and **Facilities** opens it on the
Facilities tab. Long pages scroll with Up/Down and PageUp/PageDown.

After a race the career is saved automatically and the **race summary** opens.
It has four pages (`1`-`4` or Left/Right):

| Page | Shows |
|---|---|
| SUMMARY | The result, positions lap by lap, key moments, and a verdict on each of your cars |
| SETUPS | Your setups against the best range, what they did on track, what to change next time, and an estimate of every rival's setup. `S` keeps the better one for the circuit |
| RIVALS | Every car's tyres and stops, which strategy paid, and what the best rivals did |
| ORDERS | What every car on the grid was told to do (pace, fuel mix, battery, attack or defend), with fuel and tyre wear for each lap. Up/Down picks a car |

**Race summary** at Team HQ reopens the last one, and Enter on a finished round
in the Calendar tab opens that race's. Summaries are kept for the season in
progress.

### Seasons and the board

A career runs season after season until the board sacks you or the money runs
out. Each season has a constructors target: P6 in the first, then one place
better than you finished (a top-three team is asked to hold its place).

After the last round the green bar becomes **Season review**: where you
finished against the target, the sponsor bonus, your balance, next season's
funding and target, and what the board thinks. Meeting the target pays a bonus
of 1M plus 250k for each place better. Missing it pays nothing and earns a
warning; a second miss in a row ends the career, and so does finishing a
season with no money.

**Next season** then starts the winter:

- Driver deals count down a season, and drivers whose deals end leave.
- The car keeps half of what its parts added and goes back to new v1 parts.
  Unfinished projects are refunded.
- Season funding arrives: 5M for the champions, 250k less for each place lower.
- Rival teams' cars rise and fall a little.

Sign any drivers you need, then **Start season**.

Driver deals run one to three seasons, counting the current one. Extend a deal
from the Drivers tab (Enter); the driver asks for at least the market rate for
their pace. Releasing a driver costs half the wages left on the deal. The
**History** tab lists every season of the career, and the calendar goes back
through past seasons. In a window of 107 columns or more it also shows your
firsts, the circuits where the next win is most likely and a trophy cabinet
with a cup for each title and circuit; a low window lists the trophies instead.

### Contract talks

Signing a driver or hiring a member of staff is a negotiation, and the same
rules apply to both:

- The market's **WANTS** column is what they ask now. Offer that and they sign.
- Everyone also has a lowest salary they will take, between 80% and 100% of
  their ask, which you never see. An offer at or above it is signed at the
  salary you offered.
- An offer below it gets a counter-offer: they come part of the way down, and
  the market shows their new ask and how many offers you have left.
- A third offer under their price, or any offer under 70% of their ask, ends
  talks until after the next race.
- Counter-offers last for the season. A new season starts talks afresh.

#### Signing a driver

The **Driver market** lists every free agent, quickest first, against your own
drivers. Pick one and press Enter. Choose the
contract length, then the salary: the offer screen starts at their current
ask. After a counter-offer it comes back with their new ask, until they sign,
walk out, or you press Esc.

#### Hiring staff

The **Staff market** opens on all twelve roles, each with your rating and the
best upgrade you could sign. Enter lists the candidates for a role, best first;
Up/Down picks one and Left/Right moves to another role. Signing someone brings
you back to the twelve roles. Press Enter on a candidate for three choices:

- **Sign for … a race**: their current ask, which they always accept.
- **Offer less**: type a salary. They sign, counter, or walk out, as above.
  After a counter you are back at the three choices, with their new ask.
- **Not now**.

Only the salary is negotiated:

- Staff at a rival team (marked **POACH**) ask a fifth more than a free agent,
  and their team is paid a release fee.
- The person you replace is paid severance: up to three races of their salary.
- Both are fixed amounts, paid only once the new person signs. You need them,
  plus the first race's salary, in the bank before anyone will hear an offer.
- A better HR & Recruitment manager lowers everyone's wage demands and makes
  the scouted ratings (marked `~`) exact.

Staff contracts run 10 races and renew by themselves, at the higher of their
current salary and the going rate for their rating; renewals are not
negotiated. When a rival bids for one of your staff, match the offer or let
them go for a release fee before the next race. If you do nothing, they leave.

#### Rival teams

**Rival teams** (or `R` on Team HQ) shows who works for each rival, best-placed
team first. Left/Right picks the team and Up/Down a driver or a member of
staff; the card compares them with your own. Changing team keeps the row, so
you can compare one job across the grid. Staff ratings marked `~` are scouted
guesses, as in the staff market, and Enter on a member of staff opens the same
contract talks. Rivals' drivers are under contract and cannot be signed.

#### Burnt bridges

Some people will not sign for you again for five races:

- a driver you release,
- staff you let go, or replace by hiring someone else,
- staff who leave you for a rival, so you cannot poach them straight back.

The market marks them **NO TALKS** and says when they will talk again. Rival
teams can still sign them.

A released driver also leaves your team's lines in the drivers' table. If they
never scored they drop out of it; points they did score stay with them, listed
as a free agent until another team signs them. Your constructors' points stay
with you.

Once the team is set up you can sign and release people, start parts and
upgrade facilities at any time, race weekends included.

### Practice and qualifying

Both sessions run a sector every 10 seconds at 1x. Each can also be
simulated from the menu, and the team runs the cars. The weekend goes in
order: until practice is done, the menu offers only Practice and Sim practice;
then only Qualifying and Sim qualifying; then Start the race. As in the race, orders go
to the car picked with `1` or `2`; a number after `run` is the lap count.

| Command | Purpose |
|---|---|
| `run [tyre] [laps]` | Out lap, timed laps, then back in |
| `abort` | Abandon the lap and come in |
| `auto` | The team runs this car from now on |
| `speed 1\|2\|4\|8` | Session speed |
| `skip` | The team runs both cars to the end |
| `1` / `2`, `Space`, `?` | Select car, pause, help |

- **Practice** (60 minutes): every lap adds setup for that car, worth up to
  +5 race pace at 100%. A better race engineer learns faster.
- **Car setup** (Team HQ, until qualifying): seven settings for each car, from
  the wings to tyre pressure. Practice narrows the green range the best setting
  is in. Within a click of the best costs nothing, so you can lean the car
  towards top speed, tyre life or rain; further out it loses pace. Leave it
  alone and the crew sets the car safely. Setups can be kept for a circuit.
- **Qualifying**: Q1 18 minutes, Q2 15, Q3 12. The slowest five are out after
  Q1 and after Q2. A timed lap must start before the flag. In the race each grid
  slot starts 0.5s behind the one ahead.
- **Tyres**: each car has 4 soft, 2 medium, 2 hard, 3 intermediate and 2 wet
  sets for the weekend. Sets used in practice are gone for qualifying.

### Race strategy

Start the race opens the race strategy before the grid. Each car gets a start
tyre, a planned stop (or none) and what it fits, a pace for the first five laps,
and the lap to box for rain tyres if it rains. `A` to `D` load a ready plan, `E`
puts both cars on the engineer's, the arrow keys change one choice, and `Enter`
locks the plans in. Every plan is timed in the dry and in the forecast rain.

Only the starting tyre is final. The rest are orders waiting on the pit wall:
your own pit or pace order takes their place, and **Pit, Cancel stop** calls a
planned stop off. A plan is also dropped when it no longer fits, such as a stop
for rain tyres with no rain.

The rivals plan too: every team picks from the same kind of ready plans, timed for
its own car, and a weaker strategist misjudges them by more. The screen shows your
engineer's guess at the plans of the cars starting near you.

### Racing: pit-wall commands

Press Enter to send a command. Commands never take a car number: they act on
the selected car, shown in the prompt as `CAR 1 >`. Press `1` or `2` on an
empty command line to pick the car first.

| Command | Purpose |
|---|---|
| `pit now [tyre]` | Call the car in at the end of this lap |
| `pit in <laps> [tyre]` | Schedule a pit stop |
| `pit cancel` | Cancel the car's pending pit call |
| `pace <mode>` | Set push, standard, conserve, tyre-save, or fuel-save pace. Push late: all race it costs what it gains |
| `batt <mode>` | Set harvest, balanced, attack, or defend battery deployment |
| `fuel <mode>` | Set lean, standard, or rich fuel mixture |
| `attack` | Set battle mode to attack |
| `defend` | Set battle mode to defend |
| `orders <swap\|hold\|letthrough>` | Configure team orders (both cars) |
| `radio <option>` | Reply to the selected driver's radio question |
| `speed <1\|2\|4\|8>` | Change race simulation speed |
| `pause` / `resume` | Freeze or restart the race clock (type in full) |
| `skip` | Skip to the race finish |
| `help [topic]` or `? [topic]` | Open the help overlay (pauses the race) |

Examples, where `1` and `2` are keys pressed on an empty command line:

```text
1 then  pit now hard
        pace push
2 then  fuel lean
        orders hold
        speed 4
```

When the question on the radio is from the other car, the radio panel says
`pick car 2` (or 1).

### Racing: keys

Letters are never shortcuts, so typing a command can't trigger anything by
accident. These keys work at any time:

| Key | Action |
|---|---|
| `F1` | The race: the circuit, timing, strategy, radio and your cars (the race opens here) |
| `F2` | The pit wall: timing, telemetry, radio, both cars, pit plans, battles and weather |
| `F3` | Camera: the whole circuit, or beside the selected car (at 1x and 2x) |
| `F6` | Pause or resume the race |
| `Tab` | Switch between the two screens |
| `Up` / `Down` | Recall previous commands |
| `Esc` | Clear typed command |

These keys only act on an empty command line; while you are typing they are
ordinary characters:

| Key | Action |
|---|---|
| `1` / `2` | Select car |
| `+` (or `=`) / `-` | Step the selected car's pace up or down (conserve, standard, push) |
| `Space` | Pause or resume the race |
| `?` | Open the help overlay |

### Race pacing

The race advances one sector at a time, three sectors per lap. At `speed 1`
each sector takes 10 seconds (30 seconds per lap); `speed 2`, `4`, and `8`
divide that. Commands take effect from the next sector. A pit call made with
`pit now` is served when the car completes the lap it is on, so a call made
before the car finishes sector 3 still boxes this lap. `pit in <n>` boxes at
the end of the lap `n` laps after that one. Once the next sector begins, a
call cannot be cancelled.

### Terminal sizes

Every race screen fits any terminal from 80x24 up. A bigger terminal gives
the map a bigger circuit and more timing rows; from 126x44 the race view shows
the whole field, the battles and the weather round it. The pit wall (F2) keeps the same seven panels at every size:
a short panel shows its most important lines, and a bigger terminal adds the
speed trace, the plan bars, the rain chart and more timing columns. At about
120x40 the whole field fits. Below 80x24 a message asks you to resize.

When the field does not fit, the timing table always shows the leader and
your cars, then the cars nearest yours.

### Help

Help is available from Team HQ (**Help** or `?`) and during a race (`?` on an
empty command line, or `help <topic>`). It covers the race keys and commands,
every pit-wall panel and timing column, strategy terms such as the pit window
and undercut, practice and qualifying, the management screens, car parts,
scoring, and a glossary. In a race, help pauses the clock, and closing it puts
the pause back the way it was. Inside help: Up/Down to choose or scroll, Enter
to open, Backspace for the topic list, Esc to close. `help gap` or `help tyre
age` jumps straight to a glossary term.

The text lives in `content/help.json`; each line is at most 74 characters so
it fits an 80-column screen.

## Features

- Seeded, deterministic simulation: the same seed and commands give the same
  career
- Named save slots with autosave, safe saving, and crash recovery
- A guided first-session tutorial and a tutorial race that don't affect the
  career
- A ten-round season at real circuits, each with its own track map, character
  and official number of laps, raced over 20 laps, half or the full distance
- Car setups with real trade-offs between speed, tyre life and rain
- Practice that builds car setup, and three-part qualifying with a drop zone
- Live races with tyre wear, fuel, battery, weather, race control, failures
  and overtaking
- AI teams that pit, manage pace, battery and fuel, attack, defend, and use
  team orders
- Nine car parts with condition, failure risk, and development projects
- Twelve staff roles, with a staff market and rival teams poaching your people
- Careers that run season after season: board targets and verdicts, sponsor
  bonuses, season funding, half of the car's development carried over, rival
  teams that rise and fall, and a history of every season
- Driver contracts of one to three seasons, extensions, a driver market,
  wages, and release fees
- Contract talks with drivers and staff: counter-offers, walk-outs, and no
  re-signing someone you let go (or who left for a rival) for five races
- Budgets, prize money, sponsors, and bankruptcy
- AI teams that run their own finances, development and recruitment
- A news ticker, in-game help for every screen, and a 1,000-race harness for
  balance testing

## What's next

- **Driver development:** drivers age, young drivers grow toward their
  potential, veterans decline and retire, and rookies refill the market.

## How it's built

- **Core** (`src/PaddockMaster.Core`): every game rule: domain records,
  commands, events, seeded randomness, race simulation, season, finances and
  saves.
- **CLI** (`src/PaddockMaster.Cli`): the Spectre.Console screens and the live
  pit wall. It only displays what Core decides.
- **Harness** (`src/PaddockMaster.Harness`): repeatable race runs with results
  in SQLite.
- **Tests** (`tests/PaddockMaster.Tests`): rules, saves, races, and screens
  rendered at 80x24.
- **Acceptance tests** (`tests/PaddockMaster.AcceptanceTests`): whole journeys
  played on the real program.

Design notes:

- TUI evaluation: [docs/milestone-2-tui-evaluation.md](docs/milestone-2-tui-evaluation.md)
- Engine spike: [docs/milestone-2-engine-spike.md](docs/milestone-2-engine-spike.md)
- WebGL feasibility: [docs/milestone-2-webgl-feasibility.md](docs/milestone-2-webgl-feasibility.md)
- Code interactions: [docs/code-interactions.mmd](docs/code-interactions.mmd), [step-by-step flows](docs/code-interactions.md)
- CLI and Core gaps: [docs/cli-core-gaps.md](docs/cli-core-gaps.md)
- Pit-wall notes: [docs/cli-pitwall-notes.md](docs/cli-pitwall-notes.md)
- What affects a race, measured: [docs/race-impact.md](docs/race-impact.md)
