# TournoiDelom

Multiplayer mod for **A Dance of Fire and Ice**: public or private rooms, a host who picks the map and the rules, a synchronized start, room chat, live spectating, team matches with a tournament view for streaming, a map roulette, and an end screen with confetti, tomatoes and a silly title for everyone.

The project has two programs:

- **the mod** (`TournoiDelom.dll`), installed by every player;
- **the server**, which runs on a single machine for everyone.

The mod was written for version r150 of the game (Steam, Windows). A game update may require changes.

## Install the mod

1. Close the game, then download and open [`TournoiDelom-Installer.exe`](https://github.com/dotCore-off/adofai-multiplayer/releases/latest/download/TournoiDelom-Installer.exe). It finds the game in your Steam libraries.
2. Click **Install**.
3. Click **Start the game**, then press **F8** in the menu. You can change the key with the gear button, in the top right corner of the multiplayer menu.

**To update**, click **Update** in the top left corner of the multiplayer menu. The button appears when a new version is out: it downloads it, closes the game and installs it. You can also open any version of the installer, which finds the latest one by itself. Your settings and your mappool are kept.

To find new versions, the mod asks GitHub once per game session, when you open the multiplayer menu.

**To uninstall**, open any version of the installer and click **Uninstall**. It removes only the files of the mod. Untick *Keep my settings and my mappool* to remove those too.

The installer is not signed, so Windows may show a "Windows protected your PC" message. If you downloaded it from this page, click *More info*, then *Run anyway*.

**Unity Mod Manager is not needed.** If it is already in the game, the installer leaves it alone and lets it start the mod, next to your other mods. If you remove it later, open the installer again and click **Repair**. The installer never replaces another mod loader, such as BepInEx: uninstall it first.

Turn off other multiplayer mods: they change the same parts of the game.

Some features need a recent server: the crown that names a new host appears only with server 1.9.0 or later. If the mod and the server are too far apart, the server says so when you connect.

## Play

1. Choose a name and click **Connect**. There is only one server, and the mod knows its address. If the server uses Steam accounts, skip this step: you are connected under your Steam name as soon as you open the menu.
2. Create a room, or join one from an invite, from the list or with its code. A private room asks for a password.
3. The host picks the map and the settings. Hover over a setting to see what it does.
4. Every other player clicks **Ready**. The host then clicks **Start match**, which stays greyed out until everyone is ready.

A short chime tells everyone when the last player is ready. Changing the map or the settings cancels every "ready". The host counts as ready as soon as they have the map, and can cancel the countdown.

The **Start match** button needs a server and a host in version 1.11.0 or later. Otherwise the map starts by itself once everyone is ready, as before.

**The host.** To hand the room over, the host clicks the crown next to a player, then clicks again to confirm. The old host stays in the room as a normal member; if they were spectating, they can switch back to playing. If the host leaves, another member becomes the host.

**Maps.** The host can pick an official level, a map already installed, or any map from the **Workshop** tab: search it, sort it, or paste a Workshop link. The map is downloaded for the host first, then for every player who doesn't have it. Players can't be ready until their download is done. Downloading a map subscribes you to it on Steam. A local map that isn't on the Workshop must already be installed, with the same content, for everyone.

**Map difficulty.** A star next to each map shows the difficulty given by its author, out of 10. For a Workshop map that isn't downloaded yet, only a range is known, such as 7–9: it comes from the tag that the game adds when a map is published. Nothing is shown if the author's own tags contradict it, or for the few official levels without a rating.

**Sorting.** Installed maps can be sorted by title, artist, difficulty or installation date, and official levels by title or difficulty. The Workshop sorts by trend, popularity or date; *A–Z*, *Easiest* and *Hardest* then sort the maps loaded so far. **Difficulty** keeps only the maps of a range, out of 10: on the Workshop, it searches all the maps of that range. The mappool editor has the same choices.

**Map preview.** The image of the selected map fills the map panel and, blurred, the background of the room. Its song plays while you wait, from the point chosen by its author and at the speed of the room. The speaker button in the map panel turns the song off, for you only. The tournament view plays the song too, between two matches, and has the same button. Official levels have no preview.

**Chat.** It is available in the room and on the score screens. It stays hidden while you play, and for spectators while a match is in progress. The smiley button opens a list of emojis. You can also type their name, such as `:fire:`.

**Random number.** Type `!roll` in the chat to draw a number from 0 to 100, `!roll 20` for 0 to 20, or `!roll 5 10` for 5 to 10. The server draws it and announces it to the whole room. It needs a server 1.10.0 or later: an older one shows the command as a normal message.

**Invite players.** Click the room code at the top of the room to copy an invite, then send it to your friends. They copy the message, and their game offers to join the room: one click on **Join** is enough, with no code to type. Invites to any other server are ignored.

To find invites, the mod reads the clipboard while the game is in the foreground and you are not in a room. It looks only for an invite, and the text is never stored or sent. The password of a private room is never part of an invite.

**Map roulette.** The host clicks the dice to let chance pick the map. Everyone sees the same wheel spin. From the room, it picks among the host's installed Workshop maps, or among the official levels if there are fewer than two. From the tournament view, it picks among the maps of the mappool that are still available, without the tiebreakers.

**End of a match.** Every player gets a title based on their hits, such as "Always early", "So close it hurts" or "Human metronome". On the score table, hover over a title to see why. The winner gets confetti, and the last player gets tomatoes. With teams, this happens when a team wins the whole match.

**During a match.** Pausing is disabled. Escape offers to give up: Delete confirms, Escape keeps playing.

### Spectating

The host can watch instead of playing. The map plays on their screen and replays the real hits of the player they follow, with the same timing and judgements. The top of the panel shows how far the map has played. Below, you see every player's progress, accuracy, X-Accuracy and last hit in milliseconds, plus their combo if the room is no-fail.

| Action | Control |
|---|---|
| Follow a player | Click their name, or use the arrow keys |
| Show the full score table | Tab |
| Send an emote to the player you follow | Click an emote, or use the keys 1 to 0, then V |

The view runs about one second behind the players, so that their hits have time to arrive. Spectating never changes your own progress in the game.

To keep the music smooth, the game uses a larger audio buffer (1024 samples) and at most 120 frames per second while you spectate. Your own audio and frame rate settings come back when you leave the map.

A player who finishes early sees the live score table until the match ends.

### Team matches

Turn on **Teams** in the room settings to play red against blue. New players go to the smaller team; click the team label next to a name to switch (players can move themselves, the host can move anyone). The host can also rename both teams.

| Victory setting | Team score on a map |
|---|---|
| Max combo | Sum of the players' best combos |
| Accuracy / X-Accuracy | Average of the players. A player who left counts as zero, and an eliminated player's accuracy is multiplied by their progress |

The best team earns a point. A tie, a match stopped by the host or a map played without opponents gives no point. **Best of** sets how many points win the match, and the host can correct the points from the tournament view. Once a team has won the match, the next map starts a new one at 0 - 0.

### Tournament view

A full-screen view made for streaming: team names and points at the top, one screen per player in the middle (red on the left, blue on the right), then the team scores, the current map and the messages of the chat. To write in the chat from this view, use the window of the stream mode. During a map, a live ranking takes the place of the chat. Switching between the scenes is a short crossfade. The song plays only once, for all the screens.

There are two ways to open it:

- **Join as tournament view**, with the room code or from the room list. This client doesn't play and doesn't take a player's place. A room accepts up to 4 of them.
- **Tournament view**, at the bottom of the room, for a host who is spectating.

Move the mouse to show its controls:

| Control | Effect |
|---|---|
| Match / Mappool / Showcase | Changes the scene. M switches between the player screens and the mappool |
| Screens per team | From 1 to 4, or Auto to follow the size of the largest team |
| Delay | How far the view runs behind the players, from 2 to 10 seconds (5 by default). Applies from the next map |
| Click on a screen | Shows another player of the same team, when there are more players than screens |
| Start match | Host only. Available once every player is ready and the tournament view has the map |
| Force start | Host only. Starts without waiting for anyone, after a second click to confirm. Players who don't have the map stay out of this match and follow the scores |
| Points, dice (random map), Stop match, Map and settings | Host only |
| Stream mode | Moves the controls to a separate window and turns the background green |

**Synchronization.** Unless the host forces it, a match can't start while a tournament client is still downloading the map. Once every player has loaded it, the server waits for the tournament clients and the spectators to load it too, 20 seconds at most, then starts everyone together. The view then starts after its own delay, so every hit has already arrived when it is shown. Scores follow the picture, and the point of a map appears only once its replay is over. If you see "Hits arriving late" on a screen, raise the delay.

Without teams, players are split between the two sides and the center shows the top three.

### Stream mode

Tick **Stream mode** in the controls of the tournament view before you go live:

- **The controls move to a separate window**: start and forced start, emotes, mappool, showcase, roulette, points, chat, screens and delay. Nothing shows up in the game when you use them, not even the mouse pointer. If you close the window, the controls come back in the game, with a button to open it again.
- **The background turns green** (`#00FF00`), and the panels become opaque, with the blurred picture of the map behind them. The greens of that picture are toned down, so that the panels are not keyed out. When the scene changes, only what isn't green fades. Add a chroma key filter to the game capture in OBS to remove the green. If a map has bright green in it, lower the *Similarity* of the filter.
- **The header only keeps the two teams**: their color, their name if you changed it, and one box per point needed to win. Empty boxes let your own background through. Without teams and in the Showcase scene, there is no header and the rest gets the room.
- **The map panel takes the full width** while the players play, in place of the chat and of the ranking.
- **Player screens only**, in the window, hides everything else and makes the screens bigger, for a stream that has its own layout.

The window is a web page that the game serves to this computer only. To keep it inside OBS, copy its address and add it under *Docks > Custom Browser Docks*: the address stays the same from one session to the next. Don't share it, because whoever opens it on this computer controls the view.

### Emotes

Spectators can make fun of a player with eleven animated emotes: tomatoes, a very slow turtle, a slow clap, a face that throws up all over the screen and more. In the tournament view, move the mouse over a player's screen, then click an emote. The keys 1 to 0, then V, do the same for the screen under the mouse. The emote plays on the screen of that player, for every spectator and tournament client of the room. It also works between maps.

The target sees the emotes only once their map is over, so that nothing disturbs their game. Players who want them live, in a corner of the screen, can turn this on with the gear button of the multiplayer menu.

### Mappool

The second scene of the tournament view shows every map of the tournament, grouped by category (NM, HD, HR, DT, FM, TB or any label you choose):

| State | Look |
|---|---|
| Available | Normal card |
| Picked | Bright card, with a glowing border in the color of the team |
| Banned | Dark card, with a dim border in the color of the team |

**Build the pool.** Move the mouse, then click **Edit pool**. Add maps from your installed maps, the official levels or the Workshop, without downloading them. Then set their category, their speed and their order.

**Speed of a map.** Every map of the pool has its own speed, x1.00 by default. When the host of the tournament view puts a map in the room, by a click, the roulette or the map list, the room takes the speed of that map. The host can still change it afterwards. The Showcase scene plays the map at this speed too.

**During the tournament.** A map of the pool becomes a pick as soon as the host puts it in the room. The pick goes to the team shown by **Next pick**, which then changes. If the mappool is on screen, the card of the map opens in the center with the name of the team. A map in a TB category (tiebreaker) is picked by no team. To mark maps yourself, choose **Pick**, **Ban** or **Clear** at the bottom, then click the maps. A host who is spectating can also use **To room**: clicking a map puts it in the room, after downloading it if needed.

The view returns to the player screens when a map starts.

The pool and its picks and bans are saved in `Mappool.json`, in the folder of the mod. Each computer has its own pool: to use the same one elsewhere, copy this file while the game is closed.

### Showcase

The third scene presents a map between two matches, with its picture, its numbers, its place in the mappool and the preview of its song. Then **Play map** plays it on a big screen in autoplay, with the rules of the room (speed, judgement...) and its progress above.

- It starts with the map of the room, or with the first map of the mappool. **Previous**, **Next** or a click on a label of the mappool selects another one and plays its preview. At the end, the map stays on screen: **Stop** goes back from the autoplay to the preview.
- Official levels have no preview, and the preview follows the **map music** button.
- The **Show** button next to each map in the stream window, and the **Showcase** tool of the mappool scene, select a map from any scene. It starts only once you click **Play map**.
- A map shown here is not put in the room, so it is not marked as picked and the players don't load it. It is downloaded first if needed.
- The showcase stops as soon as the host starts the match, and the view returns to the player screens.

### Who wins?

| Victory setting | Ranking |
|---|---|
| Max combo | The best combo of the match, even for an eliminated player |
| Accuracy / X-Accuracy | Players who finished the map first, then eliminated players by progress |

The other metrics break ties. If everything is identical, the win is shared. A player who forfeits never wins.

**Combo.** The game has no combo, so the mod defines one: it goes up on every Perfect (X, + or -) and drops to zero on any other hit, including EPerfect and LPerfect.

## Host the server

[This guide](deploy/GUIDE.md) installs and updates the server on Debian 13.

The address of the server is written in `src/Mod/Net/GameServer.cs`. To move the server, change it there and release a new version of the mod.

With Docker:

```
docker build -f src/Server/Dockerfile -t tournoidelom .
docker run -d --name tournoidelom --restart unless-stopped -p 27500:27500 tournoidelom
```

Add `--steam` at the end of the last command to use Steam accounts: the server then only lets in players who own the game on Steam, under their Steam name. Otherwise, they type the name they want. The guide explains how to change it on Debian.

Open TCP port 27500 in the firewall. Rooms are kept in memory: restarting the server closes them.

## Build

You need the [.NET 10 SDK](https://dotnet.microsoft.com/download), and the game, because the mod is compiled against it. If it isn't in the folder set in `Directory.Build.props`, create `Directory.Build.local.props` next to it:

```xml
<Project>
  <PropertyGroup>
    <GameDir>C:\path\to\A Dance of Fire and Ice</GameDir>
  </PropertyGroup>
</Project>
```

```
dotnet build src/Installer -c Release        # builds the mod, then dist/TournoiDelom-Installer.exe, the only file to share
dotnet build src/Mod -c Release              # only the mod, in dist/TournoiDelom
dotnet build src/Mod -t:Install              # local development version, copied into the game (see below)
dotnet test tests/Server.Tests               # tests
```

### Local development

A Debug build of the mod shows a **Server** field and accepts any address, so that you can try it against a server on your own computer. It never looks for updates. Players can't get it by mistake: the installer always contains the Release build, which has no such field.

```
dotnet run --project src/Server              # server on 127.0.0.1:27500
dotnet build src/Mod -t:Install              # close the game first; the installer must have been used once
```

To go back to the normal version, open the installer and click **Repair**.

### Release a new version

1. Change the version in `Directory.Build.props` and in `src/Mod/Info.json`, then commit.
2. Run `powershell -ExecutionPolicy Bypass -File deploy\release.ps1`.

The script runs the tests, builds the installer and pushes a tag. GitHub then tests the server on Linux, and publishes the release with the installer and the server. Players see the **Update** button the next time they start the game. GitHub can't build the mod itself, because it doesn't have the game.

The installer also works from a command line: `--install` or `--uninstall`, with `--game "path"`, `--remove-settings` and `--quiet`. It returns 0 when everything went well.

### Try it alone

In local development, start the server, create a room in the game, then add bots with the code shown at the top of the room:

```
dotnet run --project tools/Bot -- --room CODE --count 3 --seconds 30
```

Add `--password PWD` for a private room. Bots hit at a fixed pace and don't know the map, so on a very fast map the spectator view can catch up with them: `--interval 100` makes them hit every 100 ms instead of 200.

### Preview the interface

To see the screens and the animations without a server or other players, turn on **UI preview** with the gear button of the multiplayer menu, then press **F9** in the menu of the game. The panel shows the end screens, the tournament view, the roulette and the emotes with fake players. You can use every control, stream mode included: the preview works on a copy of your mappool and never saves it. The showcase is the only part that really loads a map of your mappool.

### Layout

| Folder | Content |
|---|---|
| `src/Protocol` | Messages, compiled into both the mod and the server |
| `src/Server` | Rooms, rules, ranking |
| `src/Mod` | Connection (`Net`), link with the game (`Game`), interface (`UI`) |
| `src/Installer` | Installer, with the files of the mod and of its loader inside |
| `deploy` | Server guide, service and release script |
| `tools/Bot` | Fake players |
| `tests/Server.Tests` | Tests of the server, the start of a match, the mappool, the titles, the emojis, the dice, the difficulty of the maps, the invites, the stream window, the preview and the installer, and full matches over the network |

If you change an existing message, increase `ProtocolInfo.Version`: the server then refuses mods from another version. For a new message, add a field to `Welcome` instead, as `CanSetHost` does: the mod then hides what an older server doesn't know.

## Credits

The emote and emoji images come from [Noto Emoji](https://github.com/googlefonts/noto-emoji) by Google, under the Apache License 2.0. The license is installed with the mod.

The installer contains two libraries, unmodified. Their licenses are installed in `Mods/TournoiDelom/Loader`:

- [Unity Doorstop](https://github.com/NeighTools/UnityDoorstop) 4.6.0 starts the mod without a mod manager (LGPL 2.1);
- [Harmony](https://github.com/pardeike/Harmony) 2.4.3 lets the mod change the game while it runs (MIT).

## Limits

- If Steam still shows the game as running after you close it, restart the computer once. Up to version 1.13.0, opening the stream window left a hidden Microsoft Edge that Steam took for the game.
- The tournament view runs the map once and draws it once per screen, so it needs a better graphics card than playing does. Fewer screens cost less.
- Its screens don't show the text that the game draws over the map, such as the song title.
- In free-roam sections, every screen shows the same movement: these sections have no hits to replay.
- Scores are computed by each player's game. The server rejects impossible values, but it cannot detect a cheater.
- The connection is not encrypted. Don't use a room password that you use elsewhere.
- A map that uses holds, free roam or a third planet needs the Neo Cosmos DLC. A player without it is counted as having left the match.
