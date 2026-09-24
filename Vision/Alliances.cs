// Which players count as "friendly" to the local player: the local player and every allied player.
// Allied = same team in SE's team list (GamePlayerManagerAPI.GetPlayerTeam, native teams table).
// Team 0 is treated as "no team" [unverified: SE documents 0 as its failure value], so two team-0 players
// are NOT allies. If that assumption is wrong the only effect is that allies are hidden and give no vision.
// READ-ONLY; refreshed on each vision snapshot (sim thread) and read on the main thread (benign race: a
// bool array swapped whole).
using System;
using System.Text;
using SHCDESE.API;

namespace CrusaderDEFogOfWar.Vision
{
    public static class Alliances
    {
        public const int MaxPlayers = 8; // SE GamePlayerManagerAPI.MAX_PLAYERS; valid ids 1..8

        // Index = player id (0 = neutral / animals, never friendly).
        private static bool[] _friendly = new bool[MaxPlayers + 1];
        private static string _lastTeams = "";

        public static bool IsFriendly(int playerId) =>
            (uint)playerId <= MaxPlayers && _friendly[playerId];

        /// <summary>Recompute from SE's team list. Logs the teams whenever they change.</summary>
        public static void Refresh(int localPlayerId)
        {
            var api = GamePlayerManagerAPI.Instance;
            var next = new bool[MaxPlayers + 1];
            var sb = new StringBuilder();
            int localTeam = api.IsPlayerIdValid(localPlayerId) ? api.GetPlayerTeam(localPlayerId) : 0;
            for (int p = 1; p <= MaxPlayers; p++)
            {
                int team = api.GetPlayerTeam(p);
                next[p] = p == localPlayerId || (team != 0 && team == localTeam);
                sb.Append(p).Append(':').Append(team).Append(next[p] ? "* " : " ");
            }
            _friendly = next;

            string teams = sb.ToString().TrimEnd();
            if (teams != _lastTeams)
            {
                _lastTeams = teams;
                Plugin.Logger.LogInfo($"[Vision] Teams (player:team, * = you or allied): {teams}");
            }
        }

        public static void Reset()
        {
            _friendly = new bool[MaxPlayers + 1];
            _lastTeams = "";
        }
    }
}
