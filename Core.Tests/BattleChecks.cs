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
        MeleePursuit(rules);
        CheckComputer(rules);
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
        Equal(35013L,race.NowMs,"earliest crossing wins inside a frame");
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
        simultaneous.Advance(1300);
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
        last.GetSide(Side.Player).Soldiers[1].Position=new Vec2(10.6,3);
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
    }

    internal static void CheckComputer(RuleConfig rules)
    {
        HardPrioritizesUpgrade(rules);
        HardBuildsBalancedArmy(rules);
        HardUsesTactics(rules);
        var ai=Create(rules);
        var enemy=ai.GetSide(Side.Computer);
        for(int r=1;r<=6;r++)
        for(int c=1;c<=8;c++)
        {
            enemy.Gold=rules.Units["H3"].Cost;
            True(ai.Build(Side.Computer,"H3",new Cell(r,c),out _),"fill board");
        }
        int price=rules.Evolutions["H3"].Min(x=>x.Tiers[0].Price);
        enemy.Gold=price-1;
        True(!ai.ComputerAct(Difficulty.Hard,out _) && enemy.Gold==price-1,"one short");
        enemy.Gold=price;
        True(ai.ComputerAct(Difficulty.Hard,out _) && enemy.Gold==0,"upgrade on full board");
        Equal(1,enemy.Statues.Values.Count(x=>x.EvolutionRouteId=="H3-B" && x.EvolutionTier==1),"one upgrade");
    }

    private static void MeleePursuit(RuleConfig rules)
    {
        foreach (var side in new[]{Side.Player,Side.Computer})
        foreach (var rows in new[]{0,2,-2})
        {
            var game=Create(rules);
            var enemy=Battlefield.Enemy(side);
            game.Build(side,"H1",new Cell(3,8),out _);
            game.Build(enemy,"H2",new Cell(3,8),out _);
            var statue=game.GetSide(side).Statues.Values.Single();
            True(game.Evolve(side,statue.Id,"H1-B",1,out _),"equip contact skill");
            game.Advance(35000);
            var fighter=game.GetSide(side).Soldiers.Values.Single();
            var guard=game.GetSide(enemy).Soldiers.Values.Single();
            int direction=side==Side.Player ? 1 : -1;
            fighter.Position=new Vec2(12-direction,3);
            guard.Position=new Vec2(12,3+rows);
            guard.HoldUntilMs=40000;
            game.Advance(100);
            Equal(guard.Id,fighter.LockedId,"acquire a target up to two rows away");
            True(fighter.Position.DistanceSquared(guard.Position)<1+rows*rows,"close on the target");
            True(guard.Hp==guard.MaxHp && fighter.Hits==0 && fighter.LastSkill=="","no attack or contact skill during pursuit");
            for (int i=0;i<200 && guard.Hp==guard.MaxHp;i++) game.Advance(25);
            double dx=direction*(BattlefieldLayout.PixelX(guard.Position.X)-BattlefieldLayout.PixelX(fighter.Position.X));
            double dy=(guard.Position.Y-fighter.Position.Y)*72;
            True(dx>25 && dx*dx+dy*dy<=44*44,"first damage requires contact on the enemy's front");
            True(guard.Hp<guard.MaxHp && fighter.Hits==1 && fighter.LastSkill=="快斩","attack and skill at contact");
            Equal(new Vec2(12,3+rows),guard.Position,"hold prevents pursuit");
        }

        var moving=Create(rules);
        True(moving.Build(Side.Player,"H1",new Cell(3,8),out _),"moving player build");
        True(moving.Build(Side.Computer,"H2",new Cell(3,8),out _),"moving computer build");
        moving.Advance(35000);
        var blue=moving.GetSide(Side.Player).Soldiers.Values.Single();
        var red=moving.GetSide(Side.Computer).Soldiers.Values.Single();
        blue.Position=new Vec2(11,3);
        red.Position=new Vec2(14,5);
        for (int i=0;i<120 && blue.Hits==0 && red.Hits==0;i++) moving.Advance(25);
        True(blue.LockedId==red.Id && red.LockedId==blue.Id,"moving melee units retain their locks");
        double moveDx=(BattlefieldLayout.PixelX(red.Position.X)-BattlefieldLayout.PixelX(blue.Position.X));
        double moveDy=(red.Position.Y-blue.Position.Y)*BattlefieldLayout.Row;
        True(moveDx*moveDx+moveDy*moveDy<=44*44,"moving melee units meet at contact");
        True(blue.Hits>0 || red.Hits>0,"moving melee units attack after contact");
    }

    private static void HardPrioritizesUpgrade(RuleConfig rules)
    {
        var game=Create(rules);
        var enemy=game.GetSide(Side.Computer);
        enemy.Gold=6*rules.Units["H4"].Cost;
        for (int row=1; row<=6; row++)
            True(game.Build(Side.Computer,"H4",new Cell(row,1),out _),"hard upgrade statue");
        game.SetDeckForTest(Side.Computer,new[]{"H1","H4","H5","H6","H7","E6","O7"});
        game.Advance(RuleConfig.PreparationMs + 3 * RuleConfig.RoundMs);
        enemy.Gold=rules.Evolutions["H4"][0].Tiers[0].Price;
        True(game.ComputerAct(Difficulty.Hard,out _),"hard upgrade action");
        True(enemy.Statues.Values.Any(x=>x.EvolutionTier>0),"hard upgrades before another cheap statue");
    }

    private static void HardBuildsBalancedArmy(RuleConfig rules)
    {
        var game=Create(rules);
        var enemy=game.GetSide(Side.Computer);
        game.SetDeckForTest(Side.Computer,new[]{"H1","H2","H3","H4","H5","H6","H7"});
        enemy.Gold=300;
        True(game.ComputerAct(Difficulty.Hard,out _),"hard frontline action");
        True(enemy.Statues.Values.Any(x=>rules.Units[x.UnitId].MaxHp>=400),"hard opens with frontline");
        enemy.Gold=300;
        True(game.ComputerAct(Difficulty.Hard,out _),"hard backline action");
        True(enemy.Statues.Values.Any(x=>rules.Units[x.UnitId].Range==RangeClass.Ranged),"hard adds backline");
    }

    private static void HardUsesTactics(RuleConfig rules)
    {
        var game=new GameController(rules,new Random(31));
        True(game.ConfirmDeck(Deck,Difficulty.Hard,out _),"hard tactics start");
        game.SetDeckForTest(Side.Computer,Deck);
        True(game.Build(Side.Player,"H1",new Cell(1,1),out _),"hard tactic player build");
        True(game.Build(Side.Computer,"H1",new Cell(1,1),out _),"hard tactic computer build");
        game.Advance(RuleConfig.PreparationMs);
        var enemy=game.GetSide(Side.Player).Soldiers.Values.Single();
        enemy.Hp=1;
        var computer=game.GetSide(Side.Computer);
        computer.Gold=500;
        foreach (var soldier in computer.Soldiers.Values.Concat(game.GetSide(Side.Player).Soldiers.Values))
            soldier.HoldUntilMs=long.MaxValue;
        True(game.ComputerAct(Difficulty.Hard,out _),"hard tactic action");
        True(game.CombatEvents.Any(x=>!x.Breach && x.AttackerSide==Side.Computer),"hard tactic lightning kill");
    }
}
