# Paddock Master

Paddock Master is a single-player motorsport team management game that runs
in your terminal. You run a racing team season after season: sign drivers,
hire staff, develop the car and keep the money flowing. Then each weekend you
set the car up, run practice and qualifying, plan the race and run it yourself
from a live pit wall. Each season the board
sets a constructors target; miss it two seasons in a row and you are out.

The simulation is deterministic: the same seed and the same commands always
give the same races and the same season.

![Team HQ: the next event, the budget, the next track, the condition of the car, both tables and the menu](docs/images/hq.png)

*Team HQ before the fifth race of a season. The green bar is always the next
thing to do.*

![The race: the circuit in 3D with every car on it, timing, strategy, battles and weather](docs/images/race.png)

*The race: a virtual safety car is out and the engineer asks whether to stop.*

## Getting started

### System requirements

- **Operating system:** Windows or Linux, 64-bit (x64). The download for
  Macs with Apple silicon is experimental: it is only checked to start.
- **.NET:** nothing to install for the downloads. To run from the source, the
  .NET 8 SDK or newer.
- **Terminal:** one with ANSI colour. Windows Terminal and most Linux and macOS
  terminals work. One that shows sixel images draws the race in real pixels; see
  [The live race](#the-live-race).
- **Window:** 160 columns by 51 rows shows every screen in full. On Windows the
  game opens a window of that size itself; see [The game window](#the-game-window).

### Play in the browser

The browser version needs nothing installed: open the page on a computer and
play. It is the same game, compiled to WebAssembly, and it runs entirely on the
player's own computer.

- The page makes the text fit the browser window. Press F11 for full screen.
- Careers are kept in that browser, not in the saves folder below. Clearing the
  browser's site data deletes them, and they don't move to another computer.
- Only one tab can have the game open at a time.

To build it yourself:

```bash
dotnet workload install wasm-tools
dotnet publish src/PaddockMaster.Web --configuration Release --output publish
```

Then serve `publish/wwwroot` from any web server. The **Browser version**
workflow puts it on GitHub Pages after every release.

### Download for Windows

Get `PaddockMaster.exe` from the
[latest release](https://github.com/Siyamukelo00Cebekulu/Iliterate-umbrella-pit/releases/latest)
and open it. The file isn't signed, so Windows may warn you the first time:
choose **More info**, then **Run anyway**. Careers are kept in the same folder
as when you run from the source.

### Download for Linux or macOS

Get `PaddockMaster-linux-x64.tar.gz`, or `PaddockMaster-macos-arm64.tar.gz` for
a Mac with Apple silicon, from the
[latest release](https://github.com/Siyamukelo00Cebekulu/Iliterate-umbrella-pit/releases/latest).
In a terminal, in the folder with the file (on a Mac, use the macOS file name):

```bash
tar -xzf PaddockMaster-linux-x64.tar.gz
./PaddockMaster
```

The Mac file isn't notarized by Apple, so macOS may block it the first time.
If it does, run `xattr -d com.apple.quarantine PaddockMaster` and start it again.

### Run on Windows from the source

From the repository root, in Command Prompt or PowerShell:

```powershell
.\run.cmd
```

### Run on Linux or macOS from the source

From the repository root:

```bash
./run.sh
```

### The game window

Every screen is drawn for one window size: 160 columns by 51 rows.

- **On Windows**, the game opens in its own Windows Terminal window of that size
  when the one you started it from is smaller. To play in the window you are in,
  add `--here`.
- **On Linux and macOS**, the game asks the terminal to resize itself. Many do,
  some don't.

If the window is still too small, the game says how many columns and rows are
missing before the title screen, and starts by itself once it fits. Making the
text smaller (Ctrl and `-` in most terminals) is usually enough. You can also
press Enter to play in the small window: every screen has a smaller version,
down to 80x24.

### Startup options

Put options after the script name or the executable, for example
`./run.sh --ascii`:

| Option | Effect |
|---|---|
| `--here` | Play in this window instead of opening one of the right size |
| `--no-color` | Turn colour off |
| `--ascii` | Draw the race screens with plain ASCII characters |
| `--saves <folder>` | Keep careers in another folder. Tutorial progress and crash logs go beside it |

### Your first career

The game opens on the title screen. Choose **Start** and type a team name to
begin a new career, **Load** to pick a saved career, or **Continue** to pick
up the most recent one. Press any key to skip the lights-out intro.

A new career starts with a short tutorial: Team HQ, the car, the staff, and a
rehearsal race weekend that doesn't count, with practice, qualifying, the race
strategy and the race. Press Esc at Team HQ to skip it;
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

### Build the downloads

```powershell
dotnet publish src/PaddockMaster.Cli -c Release -r win-x64 -p:PublishSingleFile=true -o publish
```

This makes `publish\PaddockMaster.exe`, one file with .NET and the game's
content inside. Use `linux-x64` or `osx-arm64` instead of `win-x64` for the
others. Pushing a tag such as `v0.6.0` builds all three on GitHub, plays the
Windows and Linux ones with the acceptance tests, checks that the Mac one starts,
and puts them on the Releases page.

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

These are the game's real screens, all from the second season of one career.
Most are the full 160x51 window. The narrower pictures are the 80x24 versions of
screens that show the same things at both sizes.

### Title screen

<details>
<summary>Show the title screen</summary>

![The title screen: the Paddock Master logo, five start lights and the menu](docs/images/title.png)

</details>

### Team view

Eight tabs: Drivers, Car, Facilities, Finances, Sponsors, Standings, Calendar
and History. Left/Right or `1`-`8` switch between them.

The **Drivers** tab shows both drivers' pace, potential, form, points and
contract, who is ahead between them, and the quickest free agents against yours.
Enter extends a contract or releases the driver; `M` opens the market and `G`
the driver growth chart.

<details>
<summary>Show the Drivers tab</summary>

![The Drivers tab: both drivers with their pace, results and contracts](docs/images/drivers.png)

</details>

The **Car** tab ranks your car against the field in each area, lists the
circuits that suit it, and passes on the upgrades your staff and drivers ask
for.

<details>
<summary>Show the Car tab</summary>

![The Car tab: the car against the field, its best circuits and the upgrades asked for](docs/images/car.png)

</details>

The **Facilities** tab shows what each level of the factory and the wind tunnel
gives and costs, and draws the building: what is built is solid, the level you
can buy next is outlined in green, and the rest is dotted.

<details>
<summary>Show the Facilities tab</summary>

![The Facilities tab: the factory drawn part by part, with what each level gives and costs](docs/images/facilities.png)

</details>

The **Calendar** tab lists every round with your results, beside a map of the
selected circuit, how well each circuit suits your car, what it asks for, the
part that could still be ready in time, and your record there.

<details>
<summary>Show the Calendar tab</summary>

![The Calendar tab: the season, a circuit map in three sectors, and how the car suits it](docs/images/calendar.png)

</details>

The **Sponsors** tab shows what the sponsor pays and when, and both targets the
board has set. It draws the car with the sponsor's name on it and shows what each
final place would pay.

<details>
<summary>Show the Sponsors tab</summary>

![The Sponsors tab: the sponsor's deal, the car carrying their name, when the money comes and what each place pays](docs/images/sponsors.png)

</details>

The **Standings** tab lists both championships: every finish of every driver, the
teams as cars on a track, the points by round, and the two rivals nearest to your
best driver with the finish that would take you past the one ahead. Before the
first race it compares the drivers by pace, or shows last season's final table.

<details>
<summary>Show the Standings tab</summary>

![The Standings tab: every finish of every driver, the teams, points by round and the nearest rivals](docs/images/standings.png)

</details>

The **Finances** tab shows what a race earns and costs on average this season,
and the latest payments. A chart follows the balance after each round and where it
is heading, beside what the balance could buy and the money still to come.

<details>
<summary>Show the Finances tab</summary>

![The Finances tab: the balance after each round and where it is heading](docs/images/finances.png)

</details>

The **History** tab lists every season of the career, your firsts, the circuits
where the next win is most likely and a trophy cabinet, with a cup for each title
and each circuit won.

<details>
<summary>Show the History tab</summary>

![The History tab: past seasons, career firsts and the trophy cabinet](docs/images/history.png)

</details>

### The markets

The staff market opens on all twelve roles, with your rating and the best
upgrade for each. The driver market has three lists: who you can sign for next
season, who is free now, and the rookies.

<details>
<summary>Show the staff market</summary>

![The staff market: twelve roles with your rating and the best upgrade for each](docs/images/staff-market.png)

</details>

<details>
<summary>Show the driver market</summary>

![The driver market: next season's drivers, a card for the selected one and your two seats](docs/images/driver-market.png)

</details>

### Drivers and staff

Everyone's contract on one timeline, how your drivers are growing, the interviews
for a seat next season, and what your engineers and HR manager work on.

<details>
<summary>Show the contracts</summary>

![Contracts: every driver and member of staff, with the races left on each deal](docs/images/contracts.png)

</details>

<details>
<summary>Show driver growth</summary>

![Driver growth: a driver's pace so far and the range the scouts expect](docs/images/driver-growth.png)

</details>

<details>
<summary>Show the interviews</summary>

![Interviews: the drivers side by side and the questions to ask them](docs/images/interviews.png)

</details>

<details>
<summary>Show who works where</summary>

![Who works where: the two race engineers and the HR manager with their jobs](docs/images/who-works-where.png)

</details>

### Inbox

The **TO DO** folder lists what waits for you, the most urgent first.

<details>
<summary>Show the to-do list</summary>

![The inbox's to-do list: what to settle before the next race and what can wait](docs/images/inbox-todo.png)

</details>

### Car & parts

Condition, risk and races left for each of the nine parts, an x-ray of the
car, and two development slots for new parts.

<details>
<summary>Show Car & parts</summary>

![Car and parts: nine parts with condition and risk, the x-ray of the car and the development slots](docs/images/car-parts.png)

</details>

### Practice and qualifying

Both sessions run live on the same picture of the circuit as the race. Press
`Enter` for the order menu: send a car out on the tyre you pick, call it in, set
its pace, or let the team run it. The red drop zone shows who is out of Q1 and
Q2. In practice the drivers say what is wrong with the car, and **Setup** works on
it.

<details>
<summary>Show qualifying</summary>

![Qualifying: the circuit, the timing with the drop zone, and the order menu](docs/images/qualifying.png)

</details>

### Car setup

Seven settings for each car. The green part of a slider is where practice says
the best setting is. The screen shows what the setup changes against the crew's,
what one click either way would do, the race forecast, and two ready ways to lean
the car: `W` towards rain, `D` towards a dry race.

![Car setup: seven sliders, the part being changed lit on the car, and the effect against the crew's setup](docs/images/car-setup.png)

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
below it, with the timing, the strategy, the radio, the battles and the weather
around them. The circuit is a model seen from a corner, with kerbs, stands and
trees, and `F3` moves the camera beside your selected car (at 1x and 2x) and
back.

![The camera beside your own car, with a small map of the circuit](docs/images/race-follow.png)

The picture is in real pixels where the terminal can show images:

- **Windows Terminal** 1.22 or newer: nothing to set.
- **VS Code:** open Settings, search for `terminal.integrated.enableImages`,
  tick it, and open a new terminal.

Any other terminal with 256 colours gets a coarser picture in coloured blocks.
Small windows without images, `--ascii` and `--no-color` show the flat map.
This is the flat map at 80x24, with the **Pit** list of the order menu open and
the engineer's question above it:

![The race at 80x24: the flat map, timing, strategy, radio and the Pit list](docs/images/race-flat.png)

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

![The help index](docs/images/help.png)

</details>

## How to play

### Team HQ

Team HQ is the home screen. It runs in one fixed amber frame, redrawn in place so
nothing scrolls away. The top shows the next event, your budget, the calendar
strip and the championship, over a map of the next track, your car and the
tables. When there is money for three more races or fewer, the budget box says so
in red.

Under them, the green bar is the next step of the season (set up the team,
start the season, practice, qualifying, the race, then the next round). The
rest of the menu keeps the same items in the same places all year. An item you
can't use yet is dimmed, and says why when you move to it:

| Group | Items |
|---|---|
| SEASON | The weekend one session at a time: practice, then qualifying, then the race sit on the green bar in turn, and beside it the team can run the same session for you (Sim practice, Sim qualifying). You cannot skip ahead. Also the tutorial race, Race summary once a race has been run, and after the last round, Season review and Next season |
| TEAM | Team view (drivers, car, money, sponsors, standings, calendar, history), Driver market, [Contracts](#contracts), Staff, Staff market, Rival teams |
| CAR | Car & parts, [Who works where](#who-works-where), Facilities, Circuit guide, and [Car setup](#setting-the-car-up) at a race weekend |
| OFFICE | [Inbox](#inbox), [Race length](#race-length), Help, Tutorial, Save game, Exit |

| Key | Action |
|---|---|
| Arrow keys | Move through the menu (Left/Right jump between columns) |
| Enter | Choose |
| `?` | Help |
| `I` / `C` / `S` / `V` / `G` / `R` | Inbox, Car & parts, Staff, Team view, Circuit guide, Rival teams |
| `K` / `J` / `D` | Contracts, Who works where, Driver growth |
| Esc | Back, or jump to Exit on the home screen |

Only the column headings (SEASON, TEAM, CAR, OFFICE) are highlighted, in
bold light amber; every item under them is plain amber, and the one under
the cursor is lit black on amber. Choices and numbers (salary, contract length) are picked
inside the frame; Esc cancels. Results of each action appear on the status
line near the bottom, typed out like an old terminal.

**Team view** opens on the Drivers tab, and **Facilities** opens it on the
Facilities tab. Long pages scroll with Up/Down and PageUp/PageDown.

#### Inbox

**Inbox** (or `I` on Team HQ) holds the emails your career brings in. The menu
shows how many you have not read, such as `Inbox (2)`. The list is on the left,
newest first, and the email under the cursor is open on the right; opening one
marks it as read.

| From | Writes about |
|---|---|
| The board's chair | The target for the season, the review after it and the funding for the next |
| The sponsor | What the deal pays, and the payment when it arrives |
| Sporting director | Each race: where both cars finished, the championship and the prize money |
| Technical director | New parts that passed or failed their tests |
| Chief mechanic | Worn parts, before they break |
| Your staff | A rival's offer, a deal that is running out, and a goodbye when you leave either unanswered |
| Your drivers | A contract that ends with the season, with four races left |
| Your race engineers | A driver who gained or lost a point of pace |
| HR manager | Next season's drivers, and each step of the interviews |

An email marked `!` waits for your answer: press Enter to match a rival's offer
or let the person go, or to talk about a driver's new deal. The email then keeps
what you decided.

Left/Right changes folder: ALL, TO DO, PEOPLE, CAR and BOARD. **TO DO** lists
what waits for you, split into what must be settled before the next race and what
can wait. Enter opens the screen for an item, and `L` puts off one that can wait
until after the next race. When two or more things must be settled before a race,
one email says so.

The inbox is saved with the career and keeps the newest 80.
Careers from older versions open with an empty one.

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
- Every driver is a year older. Some drivers of 34 or more without a team retire,
  and at least two rookies join the market.
- Drivers who [signed early](#signing-for-next-season) arrive at their new teams.

Sign any drivers you need, then **Start season**.

Driver deals run one to three seasons, counting the current one. Extend a deal
from the Drivers tab (Enter); the driver asks for at least the market rate for
their pace. Releasing a driver costs half the wages left on the deal. The
**History** tab lists every season of the career, and the calendar goes back
through past seasons.

### How drivers grow and age

Every driver changes a little after each race:

| Age | What happens |
|---|---|
| Up to 29 | Closes in on the best they can be, fastest at 21 or under |
| 30 to 33 | Holds their pace |
| 34 and over | Loses pace, more every year |

Nobody knows a driver's exact limit. **Potential** is the scouts' range for it, and
it closes in as the driver races for you, when HR scouts them, or after a test day.
A better race engineer makes a driver grow faster, and so does
[coaching](#who-works-where). A driver without a seat learns a fifth as fast.

**Driver growth** (`D` on Team HQ, or `G` on the Drivers tab) charts the pace so
far and what the scouts expect.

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

The **FREE NOW** list of the **Driver market** has every free agent, quickest
first, against your own drivers. Pick one and press Enter. Choose the
contract length, then the salary: the offer screen starts at their current
ask. After a counter-offer it comes back with their new ask, until they sign,
walk out, or you press Esc.

#### Signing for next season

After round 6 the **NEXT SEASON** list opens: rivals' drivers whose deals end with
the season, and free agents. They race where they are until it ends, then join you
in the winter. You need a seat whose driver's deal also ends.

- The quickest drivers only join a team high enough in the championship.
- After each race one rival fills a seat, the best-placed team first. After round 8
  that can be one of your own drivers, if their deal ends and you have not extended
  it.

**Interviews** tell you more before you offer. They open after round 5 and cost
60k for up to three drivers. Mark them with Space and press `I`. The HR manager then
moves on one step after each race:

| Step | What you do |
|---|---|
| Call | Nothing yet |
| Interview | Ask each driver two questions, or three with an HR manager rated 75 or more: what would make them sign, the lowest pay they take, how long they sign for, and how well they would learn |
| Test day | Pay 150k a driver for a much closer range on their potential |
| Offer | Make your offer. You can also do it earlier, and so can a rival |

Some drivers want to be number one, and leave after a season in car 2.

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

When a rival bids for one of your staff, match the offer or let
them go for a release fee before the next race. If you do nothing, they leave.

#### Contracts

**Contracts** (`K` on Team HQ) shows everyone you pay and the races left on each
deal. Staff contracts run 10 races, and renew at the higher of the current salary
and the going rate for the rating; renewals are not negotiated. `A` chooses what
happens when one ends:

- **Renews**: 10 more races without asking. Everyone starts with this.
- **Asks**: they write to you with three races left, and leave if you do nothing.

With three races or fewer left you can also renew it yourself (Enter), for 10 races,
or 20 at 8% more pay, or decide to let it run out. Driver deals never renew by
themselves.

#### Who works where

**Who works where** (`J` on Team HQ) gives jobs to your race engineers and HR
manager. A job lasts until you change it.

| Person | Job | Effect |
|---|---|---|
| Race engineer | Setup | Their car starts practice with 20% of the setup done |
| Race engineer | Coach | Their driver grows a quarter faster |
| Race engineer | Rest | Nothing extra |
| HR manager | Interviews | Moves the interviews on a step after each race |
| HR manager | Scout | One driver's potential range closes in by 2 points a race; pick them with `S` on the Driver market |
| HR manager | Contracts | Renewed staff deals cost 5% less, and HR is then busy until after the next race |

A driver and engineer who stay together get quicker: +1 pace after six races and
+2 after twelve. `X` swaps your two engineers, and both pairs start again.

#### Rival teams

**Rival teams** (or `R` on Team HQ) shows who works for each rival, best-placed
team first. Left/Right picks the team and Up/Down a driver or a member of
staff; the card compares them with your own. Changing team keeps the row, so
you can compare one job across the grid. Staff ratings marked `~` are scouted
guesses, as in the staff market, and Enter on a member of staff opens the same
contract talks. Rivals' drivers are under contract, but those whose deals end can
be [signed for next season](#signing-for-next-season).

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

### Smaller windows

The [full window](#the-game-window) is 160x51. If you play in a smaller one, every
screen still works, down to 80x24, but shows less:

- **The race** (`F1`) keeps the map, the timing, the strategy, the radio and your
  cars. The battles and the weather need 126x44.
- **The pit wall** (`F2`) keeps all seven panels and shortens them.
- **The timing table** always shows the leader and your cars, then the cars
  nearest yours.
- **The management screens** leave out charts and drawings, and show the part you
  are working on.

Below 80x24 the race asks you to make the window larger. A window bigger than
160x51 leaves the extra space empty.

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
- Drivers who grow, peak, fade and retire, and rookies who take their place
- Next season's drivers signed while this one still runs, with interviews and test
  days first, and rivals after the same people
- Jobs for your race engineers and HR manager, and pairs who get quicker together
- An inbox with a to-do list of what has to be settled before the next race
- Driver contracts of one to three seasons, extensions, a driver market,
  wages, and release fees
- Contract talks with drivers and staff: counter-offers, walk-outs, and no
  re-signing someone you let go (or who left for a rival) for five races
- Budgets, prize money, sponsors, and bankruptcy
- AI teams that run their own finances, development and recruitment
- A news ticker, in-game help for every screen, and a 1,000-race harness for
  balance testing

## What's next

None of this is in the game yet. The first three have screen designs; the last
is an idea, and details may change.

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
  rendered at several window sizes.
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

## Licence

Paddock Master is released under the [MIT licence](LICENSE). You may use, change,
share and sell it, as long as you keep the copyright notice.

It includes work by others, also under the MIT licence:

- The circuit outlines come from
  [f1-circuits](https://github.com/bacinger/f1-circuits), copyright (c) 2019-2025
  Tomislav Bacinger.
- The screens are drawn with
  [Spectre.Console](https://github.com/spectreconsole/spectre.console).

Thanks also to [Tom Shaw](https://tomshaw.dev) for
[F1 Race Replay](https://github.com/IAmTomShaw/f1-race-replay), an inspiration for
the live race view.
