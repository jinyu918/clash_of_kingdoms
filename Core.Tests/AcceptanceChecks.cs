using ClashOfKingdoms;
using static AssertEx;

internal static class AcceptanceChecks
{
    private static readonly string[] Deck={"H1","H2","H3","H4","H5","H6","H7"};
    private static GameController Start(RuleConfig rules)
    {
        var g=new GameController(rules,new Random(42));
        True(g.ConfirmDeck(Deck,Difficulty.Normal,out _),"confirm");
        g.SetDeckForTest(Side.Computer,Deck);
        return g;
    }

    public static void Run(RuleConfig rules)
    {
        Cards(rules);
        TimeAndSales(rules);
        EconomyAndCombat(rules);
        Progression(rules);
        Formations(rules);
        Targeting(rules);
        Console.WriteLine("Checked decks, reinforcement boundaries, income, snapshots, formations, strategies and projectiles");
    }

    private static void Cards(RuleConfig rules)
    {
        foreach (var invalid in new[]{"H1 H1 H3 H4 H5 H6 H7","H1 H2 H3 O1 O2 H4 H5","H1 H2 H4 H5 H6 H7 O7"})
            True(!DeckValidator.Validate(rules,invalid.Split(' '),out _),"invalid hand "+invalid);
        var counts=new HashSet<int>();
        var rng=new Random(21);
        for(int i=0;i<32;i++)
        {
            var g=new GameController(rules,rng);
            g.Advance(70000);
            Equal(0L,g.NowMs,"deck clock");
            True(g.ConfirmDeck(Deck,Difficulty.Easy,out _),"legal hand");
            var enemy=g.GetSide(Side.Computer);
            True(DeckValidator.Validate(rules,enemy.Deck,out _),"computer hand");
            counts.Add(enemy.Deck.Count(id=>rules.Units[id].Range==RangeClass.Melee));
            foreach (var s in g.Sides.Values)
            {
                string id=s.Deck.OrderBy(u=>rules.Units[u].Cost).First();
                True(g.Build(s.Side,id,new Cell(1,1),out _) && g.Build(s.Side,id,new Cell(1,2),out _),"reusable");
                int balance=s.Gold;
                foreach(var cell in new[]{new Cell(1,1),new Cell(0,2),new Cell(7,8),new Cell(1,9)})
                    True(!g.Build(s.Side,id,cell,out _),"invalid slot");
                True(!g.Build(s.Side,rules.Units.Keys.First(u=>!s.Deck.Contains(u)),new Cell(1,3),out _),"foreign card");
                Equal(balance,s.Gold,"rejection free");
            }
        }
        True(counts.SetEquals(new[]{3,4}),"both computer ratios");
    }

    private static void TimeAndSales(RuleConfig rules)
    {
        var g=Start(rules);
        const Side P=Side.Player;
        var state=g.GetSide(P);
        g.Advance(34900);
        Equal(0,g.Wave,"before first");
        g.Advance(100);
        True(g.Build(P,"H4",new Cell(1,1),out _) && g.Move(P,1,new Cell(2,4),out _),"late archer");
        g.Advance(26900);
        Equal(1,g.Wave,"before second");
        Equal(0,state.Spawned,"no immediate reinforcement");
        g.Advance(100);
        var archer=state.Soldiers.Values.Single();
        Equal(BattlefieldLayout.Spawn(P,new Cell(2,4)),archer.Position,"moved archer");
        True(!g.Move(P,1,new Cell(3,1),out _) && !g.Sell(P,1,0,out _),"locked after spawn");
        True(g.Sell(P,1,1,out _) && archer.Alive,"valid sale");
        Equal(40,state.Ledger.Last().Applied,"half price");
        True(g.Build(P,"H3",new Cell(3,1),out _),"new statue at boundary");
        archer.Hp=35;
        archer.HoldUntilMs=100000;
        g.Advance(27000);
        Equal(2,state.Spawned,"archer not produced again");
        Equal(35,state.Soldiers[archer.Id].Hp,"survivor not healed");
        Equal(106,g.Rounds.Last(x=>x.Side==P).Reward,"refund separate");
        var knight=state.Soldiers.Values.Single(x=>x.StatueId==2);
        knight.Hp=152;
        knight.HoldUntilMs=130000;
        knight.NextAttackMs=121111;
        g.Advance(27000);
        Equal(152,knight.Hp,"old knight hp");
        Equal(121111L,knight.NextAttackMs,"old knight timer");
        Equal(2,state.Soldiers.Values.Count(x=>x.StatueId==2),"reinforcement with survivor");
        g.Advance(27000);
        Equal(4,state.Spawned,"one archer and three knights");
        Equal(200,state.Ledger.Where(x=>x.Kind==LedgerKind.Build).Sum(x=>x.Applied),"pay once");
        foreach(var hp in new[]{(1,90),(90,1),(40,40)})
        {
            var end=Start(rules);
            end.GetSide(P).Hp=hp.Item1;
            end.GetSide(Side.Computer).Hp=hp.Item2;
            end.Advance(61900);
            end.Advance(27200);
            Equal(909,end.GetSide(P).Gold,"two crossed rounds");
            end.Advance(1400000);
            var winner=hp.Item1==hp.Item2 ? (Side?)null : hp.Item1>hp.Item2 ? P : Side.Computer;
            True(end.Report!.Outcome.Winner==winner,"deadline winner");
            Equal(50,end.Wave,"no wave 51");
            Equal(250,end.Rounds.Last().Reward,"final reward");
            Equal(1,end.FinalReportCount,"single report");
        }
    }

    private static void EconomyAndCombat(RuleConfig rules)
    {
        Equal(129,Economy.RoundReward(125,1),"round half up");
        foreach (var item in new[]{(149,1),(150,2),(399,2),(400,3)})
            Equal(item.Item2,Economy.BreachDamage(item.Item1),"price threshold");
        int[,] expected={{80,130,90},{130,100,80},{110,70,130}};
        for(int i=0;i<3;i++)
        for(int j=0;j<3;j++)
            Equal(expected[i,j],Combat.ResolveHit(100,(AttackType)i,(ArmorType)j,0,rules).Damage,"matrix");
        Equal(130,Combat.ResolveHit(100,AttackType.Normal,ArmorType.Medium,25,rules,1.25).Damage,"combined");
        foreach (var item in new[]{(-25,100),(0,100),(25,80),(100,50)})
            Equal(item.Item2,Combat.ResolveHit(100,AttackType.Pierce,ArmorType.Medium,item.Item1,rules).Damage,"armor");
        var g=Start(rules);
        var s=g.GetSide(Side.Player);
        for(int i=1;i<=3;i++) g.Build(s.Side,i==3?"H3":"H5",new Cell(i,1),out _);
        g.Advance(35000);
        foreach (var u in s.Soldiers.Values) u.Position=new Vec2(20.99,u.Position.Y);
        s.Gold=9997;
        g.Advance(1000);
        Equal(95,g.GetSide(Side.Computer).Hp,"group breach");
        var rewards=s.Ledger.Where(x=>x.Kind==LedgerKind.BreachReward).ToArray();
        Equal(18,rewards.Sum(x=>x.Requested),"three breaches");
        Equal(2,rewards[0].Applied,"cap");
        Equal(4,rewards[0].Overflow,"excess");
        Equal(9999,s.Gold,"balance");
        Equal(3,g.CombatEvents.Count,"no duplicate breach");
        foreach(var side in new[]{Side.Player,Side.Computer})
        foreach(var strategy in new[]{StrategyKind.Charge,StrategyKind.Hold})
        {
            var map=Start(rules);
            var army=map.GetSide(side);
            for(int row=1;row<=3;row++) map.Build(side,"H1",new Cell(row,2),out _);
            map.Advance(35000);
            var people=army.Soldiers.Values.OrderBy(x=>x.Id).ToArray();
            for(int i=0;i<3;i++) people[i].Position=new Vec2(4+8*i,3);
            True(map.UseStrategy(side,strategy,out _),"strategy");
            for (int i=0;i<3;i++)
            {
                bool local=i==(side==Side.Player?0:2);
                Equal(local ? (strategy==StrategyKind.Charge ? 1.6d:0d) : .8d,people[i].MoveRate(35000),"zone");
            }
            map.Advance(strategy==StrategyKind.Charge?2500:2000);
            Equal(.8d,people[side==Side.Player?0:2].MoveRate(map.NowMs),"effect expires");
            map.Advance(80900-map.NowMs-1);
            Equal(1L,map.GetStrategyCooldownRemaining(side),"one millisecond left");
            map.Advance(1);
            Equal(0L,map.GetStrategyCooldownRemaining(side),"ready");
        }
    }

    private static void Progression(RuleConfig rules)
    {
        var g=Start(rules);
        var s=g.GetSide(Side.Player);
        var home=new Cell(1,1);
        g.Build(s.Side,"H3",home,out _);
        g.Build(s.Side,"H3",new Cell(2,1),out _);
        s.Gold=79;
        True(!g.Evolve(s.Side,1,"H3-A",1,out var message) && message.Contains("1") &&
            s.Statues[home].EvolutionRouteId==null && s.Gold==79,"no lock on short payment");
        s.Gold=80;
        True(g.Evolve(s.Side,1,"H3-A",1,out _) && s.Gold==0,"exact price");
        s.Gold=390;
        True(!g.Evolve(s.Side,1,"H3-B",2,out _) && !g.Evolve(s.Side,2,"H3-B",2,out _),"no switching or skipping");
        True(g.Evolve(s.Side,1,"H3-A",2,out _),"finish A");
        for (int i=1;i<=3;i++) True(g.Evolve(s.Side,2,"H3-B",i,out _),"advance B");
        Equal(0,s.Gold,"two route totals");
        s.Gold=500;
        True(!g.Evolve(s.Side,1,"H3-A",3,out _) && !g.Evolve(s.Side,2,"H3-B",4,out _),"caps");
        True(g.Sell(s.Side,1,0,out _) && s.Gold==620,"only base refund");
        True(g.Build(s.Side,"H3",home,out _) && s.Statues[home].EvolutionTier==0,"new statue");
        g.Evolve(s.Side,3,"H3-A",1,out _);
        g.Advance(35000);
        var old=s.Soldiers.Values.Single(x=>x.StatueId==3);
        old.HoldUntilMs=100000;
        g.Evolve(s.Side,3,"H3-A",2,out _);
        g.Advance(27000);
        var next=s.Soldiers.Values.Single(x=>x.StatueId==3 && x!=old);
        var before=s.Gold;
        True(g.Sell(s.Side,3,1,out _) && s.Gold==before+60,"half refund only");
        True(old.MaxHp==345 && next.MaxHp==405 && old.Tier==1 && next.Tier==2 && old.Alive,"independent snapshots");
        True(g.Build(s.Side,"H3",home,out _) && s.Statues[home].EvolutionRouteId==null,"rebuild after spawn");
    }

    private static void Formations(RuleConfig rules)
    {
        var g=Start(rules);
        foreach (var s in g.Sides.Values)
        {
            for(int r=1;r<=4;r++) g.Build(s.Side,"H4",new Cell(r,3),out _);
            g.Build(s.Side,"H1",new Cell(2,4),out _);
            var front=s.Statues[new Cell(2,4)];
            var rear=new Cell(2,3);
            True(g.Preview(s.Side)[rear].Contains("Cover"),"forward cover");
            True(!g.Preview(s.Side,"H1",new Cell(5,7),front.Id)[rear].Contains("Cover"),"move breaks cover");
        }
        g.Advance(35000);
        foreach (var s in g.Sides.Values)
        {
            var rear=s.Soldiers.Values.Where(x=>x.Definition.Id=="H4").ToArray();
            True(rear.Length==4 && rear.All(x=>x.AttackIntervalMultiplier==.9),"no doubled volley");
            Equal(1,rear.Count(x=>x.FirstHitPending),"one covered archer");
            g.Sell(s.Side,s.Statues[new Cell(2,4)].Id,1,out _);
            True(rear.Single(x=>x.FirstHitPending).FormationIds.Contains("Cover"),"retain cover");
            True(!g.Preview(s.Side)[new Cell(2,3)].Contains("Cover"),"future cover removed");
        }
        var config=RuleConfig.Read(File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"Troops.txt")).Replace("120\t300\t28","120\t100\t28"),
            File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"Upgrades.txt")),File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"Spells.txt")));
        var wall=Start(config);
        var team=wall.GetSide(Side.Player);
        for(int row=1;row<=3;row++) wall.Build(team.Side,"H3",new Cell(row,1),out _);
        wall.Advance(35000);
        var first=team.Soldiers[1];
        first.HoldUntilMs=63000;
        for(int i=1;i<=2;i++) wall.Evolve(team.Side,1,"H3-A",i,out _);
        wall.Advance(27000);
        var unit=team.Soldiers.Values.Single(x=>x.StatueId==1 && x!=first);
        True(first.MaxHp==100 && first.Shield==15 && unit.MaxHp==135 && unit.Shield==20,"growth then wall");
        unit.Hp-=unit.Absorb(40);
        True(unit.Shield==0 && unit.Hp==115,"shield before health");
    }

    private static void Targeting(RuleConfig rules)
    {
        var g=Start(rules);
        var blue=g.GetSide(Side.Player);
        var red=g.GetSide(Side.Computer);
        g.Build(blue.Side,"H4",new Cell(1,1),out _);
        for(int r=1;r<=2;r++) g.Build(red.Side,"H5",new Cell(r,1),out _);
        g.Advance(35000);
        var archer=blue.Soldiers[1];
        archer.Position=new Vec2(10,3);
        var first=red.Soldiers[2];
        var second=red.Soldiers[3];
        first.Position=new Vec2(12.8,4);
        second.Position=new Vec2(12.8,2);
        foreach (var u in red.Soldiers.Values) u.NextAttackMs=100000;
        g.Advance(25);
        Equal(first.Id,archer.LockedId,"tie");
        var next=archer.NextAttackMs;
        second.Position=new Vec2(11.4,3);
        g.Advance(25);
        Equal(first.Id,archer.LockedId,"stable lock");
        first.Hp=1;
        True(g.BuySpell(blue.Side,SpellKind.Lightning,out _) && g.CastSpell(blue.Side,SpellKind.Lightning,first.Position,out _),"kill first");
        g.Advance(500);
        Equal(second.Id,archer.LockedId,"retarget");
        Equal(next,archer.NextAttackMs,"attack timer");
        Equal(second.MaxHp,second.Hp,"projectile not redirected");
        Equal(1,g.CombatEvents.Count,"one kill");
        Equal(3,blue.Ledger.Last().Applied,"mage kill reward");
    }
}
