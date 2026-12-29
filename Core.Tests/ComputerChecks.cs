using ClashOfKingdoms;
using ClashOfKingdoms.Demo;
using static AssertEx;

internal static class ComputerChecks
{
    public static void Run(RuleConfig rules)
    {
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
            True(cpu.Statues.Count>0 && cpu.Statues.Values.All(x=>x.EvolutionTier==0),"no premature upgrade");
            Equal(rules.BaseGold*7-cpu.Statues.Values.Sum(x=>rules.Units[x.UnitId].Cost),cpu.Gold,"opening paid at list prices");
            if (level==Difficulty.Easy) continue;
            True(game.Preview(Side.Computer).Values.Any(x=>x.Contains("Cover")),"protected opening");
            if (level!=Difficulty.Hard) continue;
            True(cpu.Deck.Contains("O4"),"hunter available against air");
            True(cpu.Statues.Count>=3 && cpu.Statues.Values.Any(s=>s.UnitId=="O4"),"deploy anti-air opening");
            hands.Add(string.Join(",",cpu.Deck.OrderBy(x=>x)));
        }
        True(hands.Count>=5 && hands.Any(x=>!x.Contains("O7")),"varied hard decks without compulsory bat");
        Console.WriteLine("Computer checks passed");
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
