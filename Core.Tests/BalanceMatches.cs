using ClashOfKingdoms;
using ClashOfKingdoms.Demo;

internal static class BalanceMatches
{
    private static readonly (string Name,string Deck,string Order)[] Plans =
    {
        ("shield","H1 H2 H3 H4 H5 H6 H7","H1 H4 H2 H4 H1 H4 H6 H5"),
        ("control","E2 E3 E6 H5 E4 E5 E1","E2 H5 E2 H5 E3 E4 E5 E1"),
        ("rush","O1 O2 O3 O4 O5 O6 O7","O1 O5 O3 O6 O1 O4 O2 O5"),
        ("sustain","H2 E6 H1 E5 E4 H4 H5","H2 E4 H1 E5 E6 H4 H5 H4"),
        ("air","O7 H7 E7 O2 E3 H5 O4","O7 H5 O2 E7 O7 H7 O4 E3")
    };

    public static void Run(RuleConfig rules,int start,int count)
    {
        if (count <= 0) throw new ArgumentOutOfRangeException(nameof(count));
        Console.WriteLine($"Seeds {start}..{start+count-1}, {count} matches per plan per difficulty");
        var results = (from seed in Enumerable.Range(start,count)
                       from plan in Plans from level in Enum.GetValues<Difficulty>()
                       select (seed,plan,level)).AsParallel().WithDegreeOfParallelism(Math.Min(10,Environment.ProcessorCount))
            .Select(x => (x.level,x.plan.Name,report:Play(rules,x.seed,x.plan.Deck.Split(),x.plan.Order.Split(),x.level))).ToArray();
        foreach (var group in results.GroupBy(x=>x.level).OrderBy(x=>x.Key))
        {
            var wins=group.Count(x=>x.report.Winner==Side.Player);
            var draws=group.Count(x=>x.report.Winner==null);
            Console.WriteLine($"{group.Key} player {wins}/{group.Count()} ({(double)wins/group.Count():P1}), draws {draws}, waves {group.Average(x=>x.report.Wave):F1}, "+
                string.Join(" ",group.GroupBy(x=>x.Name).OrderBy(x=>x.Key).Select(g=>$"{g.Key}={g.Count(x=>x.report.Winner==Side.Player)}")));
        }
    }

    private static (Side? Winner,int Wave) Play(RuleConfig rules,int seed,string[] deck,string[] order,Difficulty level)
    {
        var game=new GameController(rules,new Random(seed));
        AssertEx.True(game.ConfirmDeck(deck,level,out var error),error);
        var clock=new MatchClock();
        var player=game.GetSide(Side.Player);
        int[] rows={3,4,2,5,1,6};
        int next=0;
        while (game.Report==null)
        {
            if (game.Wave<RuleConfig.MaxRounds)
            {
                if (game.Wave>0 && game.Wave%3==0)
                {
                    var core=player.Statues.Values.FirstOrDefault(s=>s.EvolutionTier==0);
                    if (core!=null && player.Gold>=rules.Evolutions[core.UnitId][1].Tiers[0].Price)
                        AssertEx.True(game.Evolve(Side.Player,core.Id,core.UnitId+"-B",1,out var reason),reason);
                }
                while (next<RuleConfig.GridCapacity)
                {
                    var id=order[next%order.Length];
                    bool melee=rules.Units[id].Range==RangeClass.Melee;
                    int index=player.Statues.Values.Count(s=>rules.Units[s.UnitId].Range==rules.Units[id].Range);
                    var cell=new Cell(rows[index%6],(melee?8:7)-index/6*2);
                    if (rules.Units[id].Cost>player.Gold) break;
                    if (index>=RuleConfig.GridCapacity/2 || player.Statues.ContainsKey(cell))
                        cell=(from row in rows from col in Enumerable.Range(1,RuleConfig.GridColumns)
                              select new Cell(row,col)).First(c=>!player.Statues.ContainsKey(c));
                    AssertEx.True(game.Build(Side.Player,id,cell,out var buildError),buildError);
                    next++;
                }
            }
            if (game.Wave>0) game.UseStrategy(Side.Player,StrategyKind.Charge,out _);
            clock.Advance(game,game.UntilBoundary/1000d,level);
        }
        return (game.Report.Outcome.Winner,game.Report.Wave);
    }
}
