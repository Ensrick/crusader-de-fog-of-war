# Status: ON HOLD (2026-09-24)

User test of 0.5.0 (FogMethod = TileTint, new 800-map skirmish): **everything black except
crenellations and some other objects.** User: "It doesn't work ... put this on the back burner.
Remove the mod." The mod was removed from the game (plugins_archive\CrusaderDEFogOfWar.bak.v0.5.0,
config renamed to config\CrusaderDEFogOfWar.bak.v0.5.0).

Evidence: docs/evidence/2026-09-24_0.5.0_all_black.log
- Hook installed, "Session start (new game)" and "(map load)" logged, teams logged (1:1* 2:2 ... 8:8,
  so FFA players each have their own team).
- NO "[Vision] OnTick is firing", NO "OnTick has not fired" fallback warning, NO 30 s summary line.
  => the vision recompute never ran (or never logged), every tile stayed Unexplored = black.

Leads for the next attempt:
1. Why the Tick path never ran: StartSession fired twice (new game + map load) - check it does not
   reset the OnTick/fallback timers into a dead state; check OnTick subscription vs session state;
   the fallback's 15 s grace should have logged a warning either way.
2. Crenellations / some objects stayed unfogged: they are drawn on tilemaps or objects that do not go
   through gameTile.setTileColour.
3. Before re-enabling black-by-default, consider starting Explored (grey) or only fogging after the
   first successful vision pass, so a vision failure degrades to "no fog", not "all black".
