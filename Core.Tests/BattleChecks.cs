using ClashOfKingdoms;
using static AssertEx;

internal static class BattleChecks
{
    private static readonly string[] Deck = { "H1","H2","H3","H4","H5","H6","H7" };
    private static GameController Create(RuleConfig rules)
    {
        var g = new GameController(rules,new Random(31));
        True(g.ConfirmDeck(Deck,Difficulty.Normal,out _),"start check");
        g.SetDeckForTest(Side.Computer,Deck);
        return g;
    }

    public static void Run(RuleConfig rules)
    {
        var race=Create(rules);
        foreach (var s in race.Sides.Values)
        {
            True(race.Build(s.Side,"H1",new Cell(2,1),out _),"race build");
            s.Hp=1;
        }
        race.Advance(35000);
        race.SetSoldierPositionForTest(Side.Player,1,new Vec2(20.99,3));
        race.SetSoldierPositionForTest(Side.Computer,2,new Vec2(3.02,3));
        race.Advance(50);
        Equal(35010L,race.NowMs,"earliest crossing wins inside a frame");
        Equal(Side.Player,race.Outcome!.Value.Winner!.Value,"later crossing cannot force draw");
        Equal(1,race.CombatEvents.Count,"only first soldier crossed");

        var simultaneous=Create(rules);
        foreach (var s in simultaneous.Sides.Values)
        {
            simultaneous.Build(s.Side,"H1",new Cell(1,1),out _);
            s.Hp=1;
        }
        simultaneous.Build(Side.Player,"H1",new Cell(2,1),out _);
        simultaneous.Advance(35000);
        var blue=simultaneous.GetSide(Side.Player);
        var red=simultaneous.GetSide(Side.Computer);
        blue.Soldiers[1].Position=new Vec2(20,1);
        blue.Soldiers[2].Position=new Vec2(20,2);
        blue.Soldiers[2].Hp=1;
        blue.Soldiers[2].Grant("毒牙",Modifier.Poison,8,35000,3000,red.Soldiers[3]);
        red.Soldiers[3].Position=new Vec2(4,1);
        simultaneous.Advance(1050);
        Equal(OutcomeKind.Draw,simultaneous.Outcome!.Value.Kind,"same-time breach draw");
        Equal(2,simultaneous.CombatEvents.Count(e=>e.Breach),"two surviving breaches");
        Equal(2L,simultaneous.CombatEvents.Single(e=>!e.Breach).SoldierId,"death beats crossing");
        Equal(1,simultaneous.FinalReportCount,"single terminal result");

        var last=Create(rules);
        last.Advance(1357999);
        True(last.Build(Side.Player,"H3",new Cell(1,1),out _),"before last wave");
        last.Advance(1);
        True(!last.Build(Side.Player,"H3",new Cell(1,2),out _) &&
            !last.Evolve(Side.Player,1,"H3-A",1,out _),"last wave build lock");
        True(last.Sell(Side.Player,1,1,out _),"last wave sale allowed");
        Equal(60,last.GetSide(Side.Player).Ledger.Last().Applied,"last sale refund");
        last.GetSide(Side.Computer).Hp=1;
        last.GetSide(Side.Player).Soldiers[1].HoldUntilMs=1372000;
        last.GetSide(Side.Player).Soldiers[1].Position=new Vec2(8,3);
        last.Advance(27000);
        Equal(1385000L,last.NowMs,"breach on deadline");
        Equal(OutcomeKind.Elimination,last.Outcome!.Value.Kind,"lethal takes priority");
        Equal(50,last.Rounds.Count(x=>x.Side==Side.Player),"round 50 posted once");

        var crowd=Create(rules);
        foreach (int row in new[]{3,1,2}) crowd.Build(Side.Player,"H1",new Cell(row,2),out _);
        crowd.Build(Side.Computer,"H2",new Cell(1,1),out _);
        crowd.Advance(35000);
        var group=crowd.GetSide(Side.Player).Soldiers.Values.OrderBy(x=>x.Id).ToArray();
        Equal(5.5,group[0].Position.Y,"stable birth order");
        foreach (var u in group) u.Position=new Vec2(10,3);
        var guard=crowd.GetSide(Side.Computer).Soldiers.Values.Single();
        guard.Position=new Vec2(10.9,3);
        guard.HoldUntilMs=40000;
        crowd.Advance(900);
        True(group.Max(x=>x.Position.Y)-group.Min(x=>x.Position.Y)>.6,"surround a shared target");
        True(group.All(x=>x.LockedId==guard.Id && x.Position.DistanceSquared(guard.Position)<=1.000001),
            "attackers stay within reach");
        Equal(new Vec2(10.9,3),guard.Position,"hold prevents repositioning");

        var ai=Create(rules);
        var enemy=ai.GetSide(Side.Computer);
        for(int r=1;r<=6;r++)
        for(int c=1;c<=8;c++)
        {
            enemy.Gold=120;
            True(ai.Build(Side.Computer,"H3",new Cell(r,c),out _),"fill board");
        }
        enemy.Gold=59;
        True(!ai.ComputerAct(Difficulty.Hard,out _) && enemy.Gold==59,"one short");
        enemy.Gold=60;
        True(ai.ComputerAct(Difficulty.Hard,out _) && enemy.Gold==0,"upgrade on full board");
        Equal(1,enemy.Statues.Values.Count(x=>x.EvolutionRouteId=="H3-B" && x.EvolutionTier==1),"one upgrade");
        Console.WriteLine("Checked breach order, final wave, melee spacing and AI price boundaries");
    }
}
