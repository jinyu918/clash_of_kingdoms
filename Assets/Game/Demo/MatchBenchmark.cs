#nullable enable
using System;
using System.Collections;
using System.Linq;
using UnityEngine;

namespace ClashOfKingdoms.Demo
{
public sealed partial class KingdomsDemo
{
    private IEnumerator Benchmark()
    {
        Application.runInBackground=true;
        Screen.SetResolution(1920,1080,false);
        yield return null;
        yield return null;
        tutorial=false;
        NewDeck();
        hand.AddRange(new[] { "E3","H2","H3","H4","E5","O6","H5" });
        Begin();
        matchClock.DisableComputer();
        game.SetDeckForTest(Side.Computer,hand);
        string[] layout={ "E5","O6","H4","H5","H2","H3","E3","E3" };
        foreach (var side in game.Sides.Values)
        {
            for (int row=1;row<=RuleConfig.GridRows;row++)
            for (int col=1;col<=RuleConfig.GridColumns;col++)
            {
                var cell=new Cell(row,col);
                var id=layout[col-1];
                side.Gold=5000;
                if (!game.Build(side.Side,id,cell,out var error)) throw new InvalidOperationException(error);
                var s=side.Statues[cell];
                var route=rules.Evolutions[id][row%2];
                for (int level=1;level<=route.Tiers.Count;level++)
                    if (!game.Evolve(side.Side,s.Id,route.Id,level,out error)) throw new InvalidOperationException(error);
            }
            side.Gold=0;
        }
        preview=game.Preview(Side.Player);
        offset=8;
        game.Advance(RuleConfig.PreparationMs);
        Debug.Log($"Benchmark {Screen.width}x{Screen.height} {SystemInfo.processorType} / {SystemInfo.graphicsDeviceName} / {SystemInfo.systemMemorySize} MB");
        int wave=0,peak=0;
        bool started=false;
        double start=0;
        int frames=0;
        while (!started || Time.realtimeSinceStartupAsDouble-start<60)
        {
            if (game.Report!=null) throw new InvalidOperationException("Benchmark match ended early");
            if (game.Wave!=wave)
            {
                wave=game.Wave;
                if (Player.Spawned!=wave*RuleConfig.GridCapacity || Enemy.Spawned!=wave*RuleConfig.GridCapacity) throw new InvalidOperationException("Missing reinforcements");
                Debug.Log($"Wave {wave}: spawned {Player.Spawned+Enemy.Spawned}, present {Player.Soldiers.Count+Enemy.Soldiers.Count}");
            }
            if (!started && (game.Shots.Count>0 || game.CombatEvents.Count>0))
            {
                started=true;
                start=Time.realtimeSinceStartupAsDouble;
                Debug.Log("Contact at "+game.NowMs);
            }
            if (started)
            {
                frames++;
                peak=Math.Max(peak,Player.Soldiers.Count+Enemy.Soldiers.Count);
            }
            yield return null;
        }
        double duration=Time.realtimeSinceStartupAsDouble-start;
        Debug.Log($"Sample: {frames} frames / {duration:F3}s = {frames/duration:F2} FPS, peak {peak} soldiers");
        if (wave<3 || frames/duration<60 || Screen.width!=1920 || Screen.height!=1080)
            throw new InvalidOperationException("Performance target missed");
        for (int i=0;i<=10;i++)
        {
            NewDeck();
            Recommend();
            Begin();
            if (game.NowMs!=0 || game.Wave!=0 || game.Report!=null || game.Shots.Count!=0 || game.Rounds.Count!=0 ||
                game.Fires.Count!=0 || game.CombatEvents.Count!=0 || game.Sides.Values.Any(x=>x.Soldiers.Count!=0 ||
                x.Statues.Count!=0 || x.Spawned!=0 || x.SpellReady.Count!=0 || x.Hp!=RuleConfig.InitialHp ||
                x.Gold!=7*rules.BaseGold || x.Ledger.Count!=0 || game.GetStrategyCooldownRemaining(x.Side)>0))
                throw new InvalidOperationException("Restart left stale state");
            if (i>0)
            {
                Debug.Log($"Restart {i}: clean, {GC.GetTotalMemory(true)/1024} KiB managed");
                yield return null;
            }
            if (!game.Build(Side.Player,"H3",new Cell(1,1),out _) ||
                !game.Evolve(Side.Player,1,"H3-B",1,out _) ||
                !game.BuySpell(Side.Player,SpellKind.Barrier,out _))
                throw new InvalidOperationException("Could not prepare restart");
            game.Advance(RuleConfig.PreparationMs);
            if (!game.CastSpell(Side.Player,SpellKind.Barrier,Player.Soldiers.Values.Single().Position,out _) ||
                !game.UseStrategy(Side.Player,StrategyKind.Hold,out _))
                throw new InvalidOperationException("Missing spell or strategy");
            game.Advance(RuleConfig.RoundMs*RuleConfig.MaxRounds);
            if (game.Wave!=50 || game.Report==null || game.FinalReportCount!=1 || Enemy.Hp!=50 || Player.Spawned!=50)
                throw new InvalidOperationException("Deadline failed");
            Debug.Log($"Match {i}: wave 50 OK, {Player.Spawned} spawned, {Enemy.Hp} enemy hp");
            yield return null;
        }
        Debug.Log("Benchmark complete");
        Application.Quit();
    }
}
}
