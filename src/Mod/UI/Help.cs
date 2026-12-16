namespace TournoiDelom.UI
{
    /// <summary>Tooltips. The arrays follow the order of the displayed options (and of the protocol enums).</summary>
    internal static class Help
    {
        public const string Victory = "Decides who wins the match. The host can change it between two matches.";
        public static readonly string[] WinConditions =
        {
            "The longest streak of Perfects (X, + or -) wins. Any other hit resets the combo.",
            "The best accuracy wins. Players who finish the map always rank above eliminated ones.",
            "The best X-Accuracy wins: it rewards tighter timing than accuracy. Players who finish the map always rank above eliminated ones."
        };

        public const string NoFail = "Chooses what happens when a player misses.";
        public static readonly string[] NoFailOptions =
        {
            "A missed tile or an overload eliminates the player.",
            "Nobody is eliminated. Misses still lower accuracy and reset the combo, and everyone plays to the end."
        };

        public const string Speed = "Speed of the song and of the planets. x1.00 is the original speed. Higher is harder.";

        public const string Difficulty = "Size of the Early / Late timing window. It matters on fast sections; Perfect windows never change.";
        public static readonly string[] Difficulties =
        {
            "Widest window: hits up to about 91 ms off still count on fast sections.",
            "The game's default window: up to about 65 ms off on fast sections.",
            "Narrowest window: up to about 40 ms off on fast sections."
        };

        public const string Limit = "Which hits are accepted. A refused hit doesn't move the planets and counts as a mistake.";
        public static readonly string[] Limits =
        {
            "Normal rules: every hit from Early to Late is accepted.",
            "Early and Late hits are refused. EPerfect and LPerfect are still accepted.",
            "Only X-Perfect, Perfect + and Perfect - are accepted. Without no-fail, any other hit eliminates the player."
        };

        public const string Holds = "How hold tiles work. It has no effect on maps without holds.";
        public static readonly string[] HoldRules =
        {
            "Keep the key down for the whole hold and release it on time.",
            "Keep the key down for the whole hold, then either release it or press another key on time.",
            "You can release the key early: only the timing at the end of the hold matters."
        };

        public static readonly string[] Privacy =
        {
            "Anyone on the server can join.",
            "The room is listed, but a password is needed to join."
        };

        public static readonly string[] Roles =
        {
            "You play the map with the others.",
            "You don't play. You watch the map live, with everyone's stats, and choose which player to follow."
        };

        /// <summary>After giving up their place.</summary>
        public static readonly string[] FormerHostRoles =
        {
            "You play the map with the others. Only the host can spectate, so you can't come back to spectating by yourself.",
            Roles[1]
        };

        public const string Update = "Downloads the new version, closes the game, then installs it. Your settings and your mappool are kept.";
        public const string MenuKey = "A function key, or any key with Ctrl or Alt. Letters alone are refused, because they are used to play and to write.";
        public const string EmotesWhilePlaying = "Shows the emotes sent by spectators in a corner of the screen while you play. When this is off, you see them once your map is over.";
        public const string UiPreview = "For testing. Press F9 in the menu of the game to show the screens and the animations with fake players.";

        public const string Emojis = "Adds an emoji to your message. You can also type its name, such as :fire:";
        public const string SortLoaded = "Sorts the maps loaded so far. Click \"Load more\" at the end of the list to add others.";
        public const string LevelFilter = "Shows only the maps of this difficulty, out of 10. Maps without a known difficulty are hidden.";
        public const string Rating = "Difficulty given by the author of the map, out of 10.";
        public const string RatingRange = "Difficulty according to the Workshop, out of 10. You see the exact number once the map is downloaded.";
        public const string MakeHost = "Makes this player the new host. You stay in the room.";
        public const string MakeHostConfirm = "Click again to confirm.";
        public const string MapMusic = "Plays the song of the selected map while you wait in the room or in the tournament view, Showcase scene included. Only you hear the change.";
        public const string Invite = "Click to copy an invite, then send it to your friends. Once they copy it, their game offers to join this room.";
        public const string Host = "Host of the room.";
        public const string LeaveRoom = "Leave the room.";
        public const string Roulette = "Picks a random map among your installed Workshop maps. Everyone sees the roulette spin.";
        public const string PoolRoulette = "Picks a random map among the available ones and puts it in the room. Tiebreakers are left out. Everyone sees the roulette spin.";
        public const string Teams = "Red team against blue team. Each map won gives one point to the team.";
        public static readonly string[] TeamOptions =
        {
            "Everyone plays for themselves.",
            "Max combo adds up the team's best combos. Accuracy and X-Accuracy use the team's average: a player who leaves counts as zero, and an eliminated player's accuracy is multiplied by how far they got."
        };
        public const string BestOf = "Number of maps in the match. The first team to win more than half of them wins.";
        public const string SwitchTeam = "Click to switch team.";
        public const string TeamPoints = "Maps won by the team. A point is added after each map; the host can correct it here.";

        public const string TournamentView = "A full-screen view made for streaming: one screen per player and a single song. The host can start the match once this view has loaded the map.";
        public const string TournamentJoin = "Join to show the match, not to play: one screen per player, without taking a player's place in the room.";
        public const string TournamentScreens = "Number of player screens on each side, from 1 to 4. If a team has more players than screens, click a screen to change its player.";
        public const string TournamentDelay = "How far this view runs behind the players, so that hits arrive before they are shown. Raise it if you see \"Hits arriving late\". Applies from the next map.";

        public const string StreamMode = "For streaming this view. The controls move to a separate window, so they never appear on the stream, and the background turns green so that you can remove it with a chroma key.";

        public static readonly string[] Scenes =
        {
            "One screen per player. Press M to switch with the mappool.",
            "The maps of the tournament, with picks and bans. Press M to switch with the match.",
            "One big screen that presents a map with its song, then plays it in autoplay with the rules of the room. Only between two matches."
        };
        public const string ShowcaseMap = "Click to select this map and hear its preview. It is not put in the room, so it is not marked as picked.";
        public const string ShowcasePlay = "Plays the selected map in autoplay, or goes back to its preview.";

        public const string StartMatch = "Starts the match once every player is ready and the tournament view has the map.";
        public const string ForceStart = "Starts without waiting for anyone. Players who don't have the map stay out of this match and follow the scores.";
        public const string PoolPick = "Click a map to mark it as picked. A map put in the room is marked automatically.";
        public const string PoolBan = "Click a map to mark it as banned.";
        public const string PoolClear = "Click a map to make it available again.";
        public const string PoolToRoom = "Click a map to put it in the room. It is downloaded first if needed.";
        public const string PoolSpeed = "Speed of this map. It becomes the speed of the room when the map is put in it, and the map is shown at this speed in the Showcase scene.";
        public const string PoolReset = "Makes every map available again. The maps stay in the pool.";
        public const string NextPick = "Team that gets the next map put in the room. It changes after each pick. Click to correct it.";
        public const string PoolCategory = "Group of the map, such as NM, HD, HR, DT, FM or TB. Maps of a group are shown together. TB (tiebreaker) is never picked by a team.";

        public static readonly string[] MapTabs =
        {
            "Levels that come with the game.",
            "Workshop and local maps already on your computer.",
            "Find and download new maps from the Steam Workshop."
        };
    }
}
