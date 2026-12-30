# Paddock Master

Paddock Master is a single-player motorsport team management game that runs
in your terminal. You run a racing team season after season: sign drivers,
hire staff, develop the car and keep the money flowing. Then each weekend you
set the car up, run practice and qualifying, plan the race and run it yourself
from a live pit wall. Each season the board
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

*Team HQ three races into a season, in the smallest window the game supports
(80x24). The game draws everything in amber on black; the text screens in this
README are its own output with the colour taken out.*

![The race: the circuit in 3D with every car on it, timing, strategy, battles and weather](docs/images/race.png)

*The race in a 160x50 window: a virtual safety car is out and the engineer asks
whether to stop.*

## Getting started

### System requirements

- **Operating system:** Windows or Linux, 64-bit (x64). macOS should work
  through `run.sh`, but it isn't tested.
- **.NET:** the .NET 8 SDK or newer, to run from the source. The Windows
  download needs nothing installed.
- **Terminal:** at least 80 columns by 24 rows, with ANSI colour. Windows
  Terminal and most Linux and macOS terminals work. One that shows sixel
  images draws the race in real pixels; see [The live race](#the-live-race).

### Download for Windows

Get `PaddockMaster.exe` from the
[latest release](https://github.com/Siyamukelo00Cebekulu/Iliterate-umbrella-pit/releases/latest)
and open it. The file isn't signed, so Windows may warn you the first time:
choose **More info**, then **Run anyway**. Careers are kept in the same folder
as when you run from the source.

### Run on Windows from the source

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

Put options after the script name or the executable, for example
`./run.sh --ascii`:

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

### Build the Windows executable

```powershell
dotnet publish src/PaddockMaster.Cli -c Release -r win-x64 -p:PublishSingleFile=true -o publish
```

This makes `publish\PaddockMaster.exe`, one file with .NET and the game's
content inside. Pushing a tag such as `v0.5.0` builds the same file on GitHub,
plays it with the acceptance tests and puts it on the Releases page.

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

These are the game's real screens. The pictures are from a 160x51 window, in a
team's second season; the text ones are 80x24, three races into a career. Every
screen fits both. Track maps and the car are drawn with braille characters. If a
border in a text screen looks out of line here, it's the font your browser uses
for braille; in a terminal they line up.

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

The **Drivers** tab shows both drivers' pace, potential, form, points and
contract, who is ahead between them, and the quickest free agents against yours.
Enter extends a contract or releases the driver; `M` opens the market.

<details>
<summary>Show the Drivers tab</summary>

![The Drivers tab: both drivers with their pace, results and contracts](docs/images/drivers.png)

</details>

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

<details>
<summary>Show the Facilities tab</summary>

![The Facilities tab: the factory drawn part by part, with what each level gives and costs](docs/images/facilities.png)

</details>

The **Calendar** tab lists every round with your results, beside a map of the
selected circuit. A window of 108 columns or more adds how well each circuit
suits your car, what it asks for, the part that could still be ready in time,
and your record there.

<details>
<summary>Show the Calendar tab</summary>

![The Calendar tab: the season, a circuit map in three sectors, and how the car suits it](docs/images/calendar.png)

</details>

The **Sponsors** tab shows what the sponsor pays and when, and both targets the
board has set. A window of 130x42 or more also draws the car with the sponsor's
name on it and shows what each final place would pay.

The **Standings** tab lists both championships. In a window of 130x32 or more it
shows every finish of every driver, and the teams as cars on a track. From 44
rows it adds the points by round, and the two rivals nearest to your best driver
with the finish that would take you past the one ahead. Before the first race
it compares the drivers by pace, or shows last season's final table.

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

![The Finances tab: the balance after each round and where it is heading](docs/images/finances.png)

</details>

The **History** tab lists every season of the career. A window of 107 columns or
more adds your firsts, the circuits where the next win is most likely and a
trophy cabinet, with a cup for each title and each circuit won.

<details>
<summary>Show the History tab</summary>

![The History tab: past seasons, career firsts and the trophy cabinet](docs/images/history.png)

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

### Practice and qualifying

Both sessions run live on the same picture of the circuit as the race. Press
`Enter` for the order menu: send a car out on the tyre you pick, call it in, set
its pace, or let the team run it. The red drop zone shows who is out of Q1 and
Q2. In practice the drivers say what is wrong with the car, and **Setup** works on
it.

<details>
<summary>Show qualifying (in a terminal without images)</summary>

![Qualifying: the circuit, the timing with the drop zone, and the order menu](docs/images/qualifying.png)

</details>

### Car setup

Seven settings for each car. The green part of a slider is where practice says
the best setting is. The screen shows what the setup changes against the crew's,
what one click either way would do, the race forecast, and two ready ways to lean
the car: `W` towards rain, `D` towards a dry race.

![Car setup: seven sliders, the part being changed lit on the car, and the effect against the crew's setup](docs/images/car-setup.png)

<details>
<summary>Show car setup at 80x24</summary>

```text
 CAR SETUP · AUSTIN                                                   race: dry
┌─ SETTINGS ───────────────────────────────────────────────────────────────────┐
│                  1 IDRIS HASSAN                2 SARA KOVACS                 │
│ ► Front wing    ────━━●━━─  7                 ─────━●━──  7                  │
│   Rear wing     ────━━●━━─  7                 ──────━●━─  8                  │
│   Suspension    ━━━●━─────  medium 4          ────━●━───  medium 6           │
│   Ride height   ──━━●━━───  29 mm             ────━●━───  30 mm              │
│   Gearing       ━━━━●━────  medium 5          ━━●━━─────  short 3            │
│   Brake bias    ──━━━━●───  56.0% F           ───━●━────  55.0% F            │
│   Tyre pressure ●━━───────  22.0 psi          ──━●━─────  22.6 psi           │
│   ━━ best range  ● in range  ● outside it  ○ the crew's                      │
└──────────────────────────────────────────────────────────────────────────────┘
┌─ IDRIS HASSAN · SET BY THE CREW ─────────────────────────────────────────────┐
│ NOW         nothing changed yet                                              │
│ ◄ 6         Straight +1.2  Fast -0.3  Wear +0.8%  Wet +0.20s                 │
│ ► 8         Straight -1.2  Fast +0.3  Wear -0.8%  Wet -0.20s                 │
│ Front wing: left for faster straights; right for grip, tyre life             │
│ Practice is close: 5 to 9. More laps narrow it.                              │
│ W Wet lean: both wings 1 more, suspension 2 softer, ride height +1           │
│ D Dry lean: both wings 1 less, tyre pressure +1                              │
└──────────────────────────────────────────────────────────────────────────────┘

 ARROWS change  TAB car  C copy  W/D lean  L load  S save  R crew's  ENTER done
```

</details>

### Race strategy

After qualifying you plan the race for each car: the starting tyre, the stop, the
pace of the first laps and when to box if it rains. Each plan is timed for a dry
race and a wet one, and the engineer guesses what the cars around you will do.

![Race strategy: four ready plans, both cars' own plans, the chance of rain by lap and the rivals](docs/images/race-strategy.png)

### The live race

The race runs live, a sector at a time. `Enter` opens a menu of every
order: pit stops, pace, battery, fuel mix, battles and team orders. Nothing is
typed. Questions from the radio are answered with `Y` or `N`.

The race opens on the map: the circuit with every car on it and your two cars
below it, and on the right the timing, with strategy and the radio below. The
circuit is a model seen from a corner, with kerbs, stands and trees, and `F3`
moves the camera beside your selected car (at 1x and 2x) and back. From
126x44 the battles and the weather are on this screen too.

![The camera beside your own car, with a small map of the circuit](docs/images/race-follow.png)

The picture is in real pixels where the terminal can show images:

- **Windows Terminal** 1.22 or newer: nothing to set.
- **VS Code:** open Settings, search for `terminal.integrated.enableImages`,
  tick it, and open a new terminal.

Any other terminal with 256 colours gets a coarser picture in coloured blocks.
Small windows without images, `--ascii` and `--no-color` show the flat map.
This is the flat map at 80x24, with the **Pit** list of the order menu open and
the engineer's question above it:

```text
LAP 12/28 S3 [####------]  00:18:06  SPEED 1x  ● VSC  ▸F1 RACE  F2 WALL
╭─MAP · AUSTIN─────────────────────────────────╮╭─TIMING · 6 OF 20─────────────╮
│                                        ⢀••⠤⣤ ││   P DRIVER          GAP TYR  │
│                                •1⣀⣠••••⠉ ⢀•⠃ ││   1 Felix Becker LEADER H11  │
│                    ⢀⣀⣀•⣀⠤⠤⠤⠖⠒⠚⠉⠉⠁       ⣰⠋   ││   3 Ben Ito       +14.7 H11  │
│        STADIUM  ⢾⡉⠉⠉                  ⢠⠞⠁    ││  ►4 Idris Hassan  +15.3 H11  │
│              ⢰⡓⢦⡀⠹⣄    ⢀•⣄⣀⡀ ⢀⡴⠋••2⠤•⠚⠁      ││   5 Jade Laurent  +17.4 H11  │
│     ⢀⣠⠤⣄      ⠳⡄⠳⠤•   ⢠⠏   ⠉⠉⠉               ││  13 Daniel Costa  +30.8 H11  │
│ ⢀⡤⠖⠋⠉  ⠈⢳⡀     ⢹    ⢀⣠⠞ ESSES                ││ ►14 Sara Kovacs   +32.0 H11  │
│ ⠘⠲⣄      ⠙⢦⣀⢀⣀⡤⠏   ⢀⠏                        │╰──────────────────────────────╯
│   ⠈⠑⢦⡀      ⠉   ⢀⣠⠖⠋                         │╭─STRATEGY─────────────────────╮
│      ⠉⠲⣄      ⢠⠞⠉                            ││ PLAN 1 stop L12, hards  P3   │
│        ⠈⠙▮⡀   ⢸                              ││ NEXT pit window open  to L12 │
│           ⠈⠳⣄⡀⠘⡆                             │╰──────────────────────────────╯
│              ⠙⠦⠼ TURN 1                      │╭─RADIO 2 NEW──────────────────╮
│ 1 2 you  • field  SC safety car  F3 follow   ││ L11 ENG > Idris Hassan       │
╰──────────────────────────────────────────────╯│ Box this lap? Virtual safety │
╭─YOUR CARS────────────────────────────────────╮│ car: a stop costs 12s        │
│ 1 I. HASSAN   P4 ▲2 H 11L ▄▄▄▁▁ 47kg STD     ││ instead of 20s.              │
│ 2 SARA KOVACS P14 H 11L ▄▄▄▁▁ 46kg STD       ││                              │
╰──────────────────────────────────────────────╯╰──────────────────────────────╯
╭ CAR 1  Box this lap?                   Y  Box this lap (Hard)   N  Stay out  ╮
│ CAR 1 > PIT THIS LAP ↑↓   Soft   Medium  ▸Hard   Inter   Wet   Cancel stop   │
╰──────────────────────────────────────────────────────────────────────────────╯
```

`F2` is the pit wall: every number behind the race on one screen.

<details>
<summary>Show the pit wall (F2)</summary>

![The pit wall: timing, both cars, pit plans, telemetry, battles, radio and weather](docs/images/pit-wall.png)

</details>

### Race summary

After the flag, four pages explain the race: what happened, the setups, the
rivals' strategies, and every order every car was given.

<details>
<summary>Show the race summary</summary>

![The race summary: the result, positions lap by lap, key moments and your cars](docs/images/race-summary.png)

</details>

### In-game help

Help is one key away: `?` at Team HQ and in a race.

<details>
<summary>Show the help index</summary>

```text
╔══════════════════════════════════════════════════════════════════════════════╗
║ HELP                                                                         ║
║                                                                              ║
║  > Race keys                     help keys                                   ║
║    Tutorial race                 help tutorial                               ║
║    Race orders                   help commands                               ║
║    Pit stops                     help pit                                    ║
║    Weather and wet tyres         help weather                                ║
║    Race control and flags        help racecontrol                            ║
║    Pace modes                    help pace                                   ║
║    Battery and fuel mix          help battery                                ║
║    Team orders                   help orders                                 ║
║    Team radio                    help radio                                  ║
║    Practice and qualifying       help sessions                               ║
║    Race strategy                 help plans                                  ║
║    Speed, pause and skip         help speed                                  ║
║    The track picture             help picture                                ║
║    The race screens              help screen                                 ║
║    Timing columns                help timing                                 ║
║    Your cars                     help car                                    ║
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
| CAR | Car & parts, Facilities, Circuit guide, and [Car setup](#setting-the-car-up) at a race weekend |
| OFFICE | [Race length](#race-length), Help, Tutorial, Save game, Exit |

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
| SETUPS | Your setups against the best range, what they did on track, what to change next time, and an estimate of every rival's setup. `S` saves the better one for the circuit |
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

### Race length

**Office ▸ Race length** sets how long the season's races are. You can change it
between weekends; a weekend that has begun keeps its laps.

| Circuit | Official laps | Half distance |
|---|---|---|
| Silverstone | 52 | 26 |
| Monza | 53 | 27 |
| Spa | 44 | 22 |
| Suzuka | 53 | 27 |
| Austin | 56 | 28 |
| Interlagos | 71 | 36 |
| Barcelona | 66 | 33 |
| Montreal | 70 | 35 |
| Melbourne | 58 | 29 |
| Bahrain | 57 | 29 |

- **Half distance** is what a new career starts with.
- **Official laps** runs every race at its real length. At 1x a lap takes 30
  seconds, so use 2x to 8x for a shorter evening.
- **20 laps** is the same short race everywhere.

Half distance and official races always need a stop, because one tank does not
last them. A 20 lap race usually needs none.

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
to the car picked with `1` or `2`, from the menu `Enter` opens.

| Order | Purpose |
|---|---|
| Run | Out lap, timed laps, then back in: pick the tyre, `Up`/`Down` for the laps |
| Long run | Six laps on mediums (practice) |
| Box | Give up the lap and come in |
| Setup | Act on the driver's feedback (practice) |
| Pace | Save, standard or push |
| Team runs it | The team runs this car from now on |
| Session | Speed, or the team runs both cars to the end |

- **Practice** (60 minutes): every lap adds setup for that car, worth up to
  +5 race pace at 100%. A better race engineer learns faster.
- **Qualifying**: Q1 18 minutes, Q2 15, Q3 12. The slowest five are out after
  Q1 and after Q2. A timed lap must start before the flag. In the race each grid
  slot starts 0.5s behind the one ahead.
- **Tyres**: each car has 4 soft, 2 medium, 2 hard, 3 intermediate and 2 wet
  sets for the weekend. Sets used in practice are gone for qualifying.

### Setting the car up

**Car setup** at Team HQ is open from the start of the weekend until qualifying;
after that both setups are fixed for the race. Leave it alone and the crew sets
the cars safely.

| Setting | Move left for | Move right for |
|---|---|---|
| Front wing | Faster straights | Grip, tyre life |
| Rear wing | Faster straights | Grip, rain |
| Suspension | Soft: tyres, rain | Firm: fast corners |
| Ride height | Fast corners | Rain, slow corners |
| Gearing | Slow corners | Top speed, fuel |
| Brake bias | Slow corners | Braking |
| Tyre pressure | Tyre life | Straights |

Every driver has a best setting for each of them at each circuit, the same every
season. Practice narrows the green range it is in. Within one click of the best
costs nothing, so there is room to lean the car; each click further out loses
about 0.05s a lap.

| Key | Action |
|---|---|
| Up / Down | Pick a setting |
| Left / Right | Move it one click |
| `Tab`, `1` / `2` | Change car |
| `C` | Copy the other car's setup |
| `W` / `D` | Lean the crew's setup towards rain, or towards a dry race |
| `S` / `L` | Save the setup for this circuit, or load the saved one |
| `R` | Back to the crew's setup |
| Enter or Esc | Done |

### Planning the race

Start the race opens the race strategy before the grid. Each car gets a start
tyre, a planned stop (or none) and what it fits, a pace for the first five laps,
and the lap to box for rain tyres if it rains. `A` to `D` load a ready plan, `E`
puts both cars on the engineer's, the arrow keys change one choice, and `Enter`
locks the plans in. Every plan is timed in the dry and in the forecast rain.

Half distance and official races need at least one stop, because a tank does not
last them; a 20 lap race usually needs none. The screen marks a plan that runs out
of fuel with `no fuel`.

Only the starting tyre is final. The rest are orders waiting on the pit wall:
your own pit or pace order takes their place, and **Pit, Cancel stop** calls a
planned stop off. A plan is also dropped when it no longer fits, such as a stop
for rain tyres with no rain.

The rivals plan too: every team picks from the same kind of ready plans, timed for
its own car, and a weaker strategist misjudges them by more. The screen shows your
engineer's guess at the plans of the cars starting near you.

### Racing: orders

Press `Enter` to open the order menu, choose with `Left` and `Right`, and press
`Enter` to pick. Orders act on the selected car, shown in the prompt as
`CAR 1 >`; press `1` or `2` to pick the car first. Nothing is typed.

| Menu | Orders |
|---|---|
| Pit | Box this lap or a later one (`Up`/`Down`) for the tyre you pick, or cancel the stop |
| Pace | Save, standard, push, save tyres, save fuel. Push late: all race it costs what it gains |
| Battery | Harvest, balanced, attack, defend |
| Fuel | Lean, standard or rich mixture. Rich empties the tank sooner, so it pays late in a stint with fuel to spare |
| Battle | Attack the car ahead or defend the place, for three laps |
| Team orders | Both cars: hold position, swap places, let faster cars by |
| Reply | Every answer to the engineer's question; `Y` and `N` give the first and last |
| Race | Speed 1x to 8x, skip to the flag, leave the race |

A question comes up in the blue bar above the order line, with its answers on a
green `Y` and a red `N` button. It names the car that asked, and the answer goes
to that car whichever is selected.

### Racing: keys

These keys work at any time. Any other letter does nothing.

| Key | Action |
|---|---|
| `F1` | The race: the circuit, timing, strategy, radio and your cars (the race opens here) |
| `F2` | The pit wall: timing, telemetry, radio, both cars, pit plans, battles and weather |
| `F3` | Camera: the whole circuit, or beside the selected car (at 1x and 2x) |
| `F6` | Pause or resume the race |
| `Tab` | Switch between the two screens |
| `Enter` | Open the order menu, then pick the marked choice |
| `Esc` | Back in the order menu |
| `1` / `2` | Select car |
| `Y` / `N` | Answer the question in the bar |
| `+` (or `=`) / `-` | Step the selected car's pace up or down (save, standard, push) |
| `Space` | Pause or resume the race |
| `?` | Open the help overlay |

### Race pacing

The race advances one sector at a time, three sectors per lap. At 1x
each sector takes 10 seconds (30 seconds per lap); 2x, 4x and 8x divide that.
Orders take effect from the next sector. A stop called for this lap is served
when the car completes the lap it is on, so a call made before the car finishes
sector 3 still boxes this lap. Once the next sector begins, a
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

The management screens also grow with the window. Car setup and race strategy
show everything at once from about 150x47; smaller windows show the part you are
working on.

### Help

Help is available from Team HQ (**Help** or `?`) and during a race (`?`).
It covers the race keys and orders,
every pit-wall panel and timing column, strategy terms such as the pit window
and undercut, practice and qualifying, the management screens, car parts,
scoring, and a glossary. In a race, help pauses the clock, and closing it puts
the pause back the way it was. Inside help: Up/Down to choose or scroll, Enter
to open, Backspace for the topic list, Esc to close.

The text lives in `content/help.json`; each line is at most 74 characters so
it fits an 80-column screen.

## Features

- Seeded, deterministic simulation: the same seed and commands give the same
  career
- Named save slots with autosave, safe saving, and crash recovery
- A guided first-session tutorial and a tutorial race that don't affect the
  career
- A ten-round season at real circuits, each with its own track map, character
  and official number of laps
- Three race lengths: 20 laps, half distance, or each circuit's official laps
- Car setups with real trade-offs between speed, tyre life and rain, and the
  effect of every click shown before you make it
- A race plan for each car before the start, timed for a dry and a wet race, and
  rivals who plan theirs too
- Every order picked from one menu, in practice, qualifying and the race
- A race drawn in 3D, with a camera that follows your car
- Four pages after every race that explain why it went the way it did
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
- Facilities you can see grow, a balance chart that looks ahead, and a trophy
  cabinet
- Driver contracts of one to three seasons, extensions, a driver market,
  wages, and release fees
- Contract talks with drivers and staff: counter-offers, walk-outs, and no
  re-signing someone you let go (or who left for a rival) for five races
- Budgets, prize money, sponsors, and bankruptcy
- AI teams that run their own finances, development and recruitment
- A news ticker, in-game help for every screen, and a 1,000-race harness for
  balance testing

## What's next

None of this is in the game yet. The first three have screen designs; the rest
are plans, and details may change.

- **Car development and CFD:** a part goes through five stages: draw it, test it
  in CFD, check it in the wind tunnel, build it, race it. You choose what it is
  for (less drag or more grip), how wide its working range is and how close to
  the rules it sits. CFD shows the airflow over the old and new part. Computer
  and tunnel time is limited, and teams that finished lower get more. A CFD
  Centre joins the factory and the wind tunnel as a third facility.
- **Morale and loyalty:** drivers and staff have a mood that changes how well
  they work, and loyalty that decides who will talk to other teams. The game says
  why someone is unhappy and what would help: a bonus, a raise, a new contract or
  a team day. Changing too many people in a season costs everyone morale.
- **Salary cap:** one pay limit for every team, covering drivers and staff, with a
  tax for going over. Rival teams bid for your people, and you match the bid, beat
  it or let them go.
- **Driver development:** drivers age, young drivers grow toward their
  potential, veterans decline and retire, and rookies refill the market.
- **Multiplayer:** racing against other people's teams. It is an idea at this
  stage: how it will work has not been designed.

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
- Code interactions: [docs/code-interactions.mmd](docs/code-interactions.mmd)
- CLI and Core gaps: [docs/cli-core-gaps.md](docs/cli-core-gaps.md)
- Pit-wall notes: [docs/cli-pitwall-notes.md](docs/cli-pitwall-notes.md)
- What affects a race, measured: [docs/race-impact.md](docs/race-impact.md)
