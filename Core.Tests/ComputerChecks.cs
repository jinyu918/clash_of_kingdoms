using ClashOfKingdoms;
using ClashOfKingdoms.Demo;
using static AssertEx;

internal static class ComputerChecks
{
    public static void Run(RuleConfig rules)
    {
        OpeningVariety(rules);
        ReactToEarlyUpgrade(rules);
        BattleChecks.CheckComputer(rules);
        ReuseLightning(rules);
        ReinforceBreach(rules);
        RespondToDeployment(rules);
        var air="O7 H7 E7 O2 E3 H5 O4".Split();
        var hands=new HashSet<string>();
        foreach (var level in Enum.GetValues<Difficulty>())
        for (int seed=0;seed<40;seed++)
        {
            var game=new GameController(rules,new Random(seed));
            True(game.ConfirmDeck(air,level,out var error),error);
            var cpu=game.GetSide(Side.Computer);
            new MatchClock().Advance(game,34.975,level);
            True(cpu.Statues.Count>0 && (level!=Difficulty.Easy || cpu.Statues.Values.All(x=>x.EvolutionTier==0)),"easy builds first");
            int spent=cpu.Statues.Values.Sum(x=>rules.Units[x.UnitId].Cost + (x.EvolutionRouteId==null ? 0 :
                rules.Evolutions[x.UnitId].Single(r=>r.Id==x.EvolutionRouteId).Tiers.Take(x.EvolutionTier).Sum(t=>t.Price)));
            Equal(rules.BaseGold*7-spent,cpu.Gold,"opening paid at list prices");
            if (level==Difficulty.Easy) continue;
            True(game.Preview(Side.Computer).Values.Any(x=>x.Contains("Cover")),"protected opening");
            if (level!=Difficulty.Hard) continue;
            True(cpu.Deck.Contains("O4"),"hunter available against air");
            True(cpu.Statues.Count>=2 && cpu.Statues.Values.Any(s=>s.UnitId=="O4"),"deploy anti-air opening");
            hands.Add(string.Join(",",cpu.Deck.OrderBy(x=>x)));
        }
        True(hands.Count>=5 && hands.Any(x=>!x.Contains("O7")),"varied hard decks without compulsory bat");
        Console.WriteLine("Computer checks passed");
    }

    private static void OpeningVariety(RuleConfig rules)
    {
        var openings=new List<string>();
        var hands=new HashSet<string>();
        var timings=new List<int>();
        for (int seed=0;seed<80;seed++)
        {
            var game=new GameController(rules,new Random(seed));
            True(game.ConfirmDeck(BalanceMatches.Recommended.Split(),Difficulty.Hard,out var error),error);
            var cpu=game.GetSide(Side.Computer);
            hands.Add(string.Join(",",cpu.Deck.OrderBy(x=>x)));
            var clock=new MatchClock();
            clock.Advance(game,35,Difficulty.Hard);
            openings.Add(string.Join(",",cpu.Statues.Values.Select(s=>s.UnitId).OrderBy(x=>x)));
            while (game.Wave<8 && cpu.Statues.Values.All(s=>s.EvolutionTier==0))
                clock.Advance(game,27,Difficulty.Hard);
            timings.Add(cpu.Statues.Values.Any(s=>s.EvolutionTier>0) ? game.Wave : 9);
        }
        int common=openings.GroupBy(x=>x).Max(g=>g.Count());
        Console.WriteLine($"Recommended vs hard: {hands.Count} decks, {openings.Distinct().Count()} openings, most common {common}/80, first evolved wave "+
            string.Join(" ",timings.GroupBy(x=>x).OrderBy(g=>g.Key).Select(g=>$"{g.Key}={g.Count()}")));
        True(hands.Count>=20 && openings.Distinct().Count()>=10 && common<=20,"varied armies for the same opponent");
        True(timings.Count(x=>x==1)>=12 && timings.Count(x=>x>=3 && x<=8)>=12,"both early and delayed evolution");
    }

    private static void ReactToEarlyUpgrade(RuleConfig rules)
    {
        foreach (bool evolved in new[]{false,true})
        {
            var game=Start(rules);
            True(game.Build(Side.Player,"H2",new Cell(3,8),out _),"king deployed");
            if (evolved) True(game.Evolve(Side.Player,1,"H2-B",1,out _),"early summoner");
            True(game.Build(Side.Computer,"H2",new Cell(3,8),out _),"anchor");
            True(game.Build(Side.Computer,"H4",new Cell(3,7),out _),"support");
            game.Advance(RuleConfig.PreparationMs);
            var cpu=game.GetSide(Side.Computer);
            cpu.Gold=300;
            True(game.ComputerAct(Difficulty.Hard,out _),"respond to first wave");
            Equal(evolved ? 2 : 3,cpu.Statues.Count,"switch from building to evolution against an upgraded king");
            Equal(evolved ? 1 : 0,cpu.Statues.Values.Sum(x=>x.EvolutionTier),"match early investment");
        }
    }

    private static GameController Start(RuleConfig rules)
    {
        var game=new GameController(rules,new Random(42));
        var deck="H1 H2 E2 H4 O4 H5 H7".Split();
        True(game.ConfirmDeck(deck,Difficulty.Hard,out var error),error);
        game.SetDeckForTest(Side.Computer,deck);
        return game;
    }

    private static void ReuseLightning(RuleConfig rules)
    {
        var game=Start(rules);
        True(game.Build(Side.Player,"H1",new Cell(3,8),out _),"lightning target");
        True(game.Build(Side.Computer,"H1",new Cell(3,8),out _),"lightning ally");
        True(game.BuySpell(Side.Computer,SpellKind.Lightning,out _),"buy once");
        game.GetSide(Side.Computer).Gold=0;
        game.Advance(RuleConfig.PreparationMs);
        game.GetSide(Side.Player).Soldiers.Values.Single().Hp=1;
        True(game.ComputerAct(Difficulty.Hard,out _) && game.GetSide(Side.Player).Soldiers.Count==0,
            "owned spell can finish an enemy without gold");
    }

    private static void ReinforceBreach(RuleConfig rules)
    {
        var game=Start(rules);
        True(game.Build(Side.Player,"H1",new Cell(1,8),out _),"breach setup");
        game.Advance(RuleConfig.PreparationMs);
        var player=game.GetSide(Side.Player);
        player.Soldiers.Values.Single().Position=new Vec2(20.999,5.5);
        game.Advance(50);
        var cpu=game.GetSide(Side.Computer);
        True(cpu.Hp<100,"breach registered");
        cpu.Gold=2000;
        for (int row=3;row<=5;row++)
        {
            True(game.Build(Side.Computer,"H1",new Cell(row,8),out _),"line");
            True(game.Build(Side.Computer,"H4",new Cell(row,7),out _),"backline");
        }
        True(game.ComputerAct(Difficulty.Hard,out _) && cpu.Statues.Keys.Any(x=>x.Row==1),
            "reinforce the breached row");
    }

    private static void RespondToDeployment(RuleConfig rules)
    {
        var game=Start(rules);
        True(game.Build(Side.Player,"H7",new Cell(3,7),out _),"air unit");
        True(game.Build(Side.Computer,"H1",new Cell(3,8),out _),"front");
        game.Advance(RuleConfig.PreparationMs);
        var cpu=game.GetSide(Side.Computer);
        cpu.Gold=200;
        True(game.ComputerAct(Difficulty.Hard,out _) && cpu.Statues.Values.Any(x=>x.UnitId=="O4"),
            "respond to actual flight after opening");
    }
}
