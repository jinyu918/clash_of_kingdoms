using ClashOfKingdoms;
using static AssertEx;
using static ClashOfKingdoms.Modifier;

internal static class EvolutionChecks
{
    private static (GameController game,SoldierState unit) Spawn(RuleConfig rules,string route,int tier)
    {
        var game=new GameController(rules,new Random(9));
        True(game.ConfirmDeck(new[]{"H1","H2","H3","H4","H5","H6","H7"},Difficulty.Normal,out _),"start");
        var team=game.GetSide(Side.Player);
        team.Gold=5000;
        game.SetDeckForTest(team.Side,new[]{route[..2]});
        True(game.Build(team.Side,route[..2],new Cell(3,8),out _),route);
        for (int i=1;i<=tier;i++) True(game.Evolve(team.Side,1,route,i,out _),route+i);
        game.Advance(RuleConfig.PreparationMs);
        var unit=team.Soldiers.Values.Single();
        unit.Position=new Vec2(10,3);
        unit.NextAttackMs=unit.HoldUntilMs=long.MaxValue;
        return (game,unit);
    }

    private static SoldierState Add(GameController game,RuleConfig rules,string id,double x,Side side=Side.Computer)
    {
        var army=game.GetSide(side).Soldiers;
        var s=new SoldierState(100+game.Sides.Values.Sum(t=>t.Soldiers.Count),side,0,rules.Units[id],new Vec2(x,3),2000,10)
            { HoldUntilMs=long.MaxValue,NextAttackMs=long.MaxValue };
        army.Add(s.Id,s);
        return s;
    }

    public static void Run(RuleConfig rules)
    {
        var druidBase=rules.Units["E6"];
        var bearBase=druidBase with { MaxHp=420,Attack=30 };
        var giantBear=rules.Evolutions["E6"][0].Tiers[1];
        Equal(druidBase,rules.Evolutions["E6"][0].Tiers[0].Apply(druidBase),"first tier only boosts bear form");
        Equal(bearBase with { MaxHp=1428,Attack=92 },giantBear.ApplyBear(bearBase),"bear route boosts both stats");
        Equal(1638,rules.Evolutions["E6"][1].Tiers[0].ApplyBear(bearBase).MaxHp,"shared health survives transformation");

        Equal(bearBase with { MaxHp=882,Attack=53 },rules.Evolutions["E6"][0].Tiers[0].ApplyBear(bearBase),"first bear form");
        Equal(771,Spawn(rules,"H1-B",2).unit.MaxHp,"second tier combo warrior health");
        Equal(1024,Spawn(rules,"H1-B",3).unit.MaxHp,"third tier combo warrior health");
        Equal(656,Spawn(rules,"H3-B",1).unit.MaxHp,"first tier assault knight health");
        Equal(13,Spawn(rules,"O7-A",2).unit.Definition.Armor,"blood pact armor");

        var upgrades=File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"Upgrades.txt"));
        var changed=Program.LoadRules(upgrades: upgrades.Replace("Armor=5,Health=70,Attack=40","Health=40,Armor=9")).Evolutions["H1"][0].Tiers[0];
        Equal("生命+40%、护甲+9",changed.Bonus,"bonus follows numeric data");
        Equal(322,changed.Apply(rules.Units["H1"]).MaxHp,"primary growth follows numeric data");
        Equal(19,changed.Apply(rules.Units["H1"]).Armor,"secondary growth follows numeric data");
        try
        {
            Program.LoadRules(upgrades: upgrades.Replace("Armor=5,Health=70,Attack=40","Health=30,Health=5"));
            throw new InvalidOperationException("duplicate growth accepted");
        }
        catch (InvalidDataException) { }

        var hunterRules=Program.LoadRules(upgrades: upgrades.Replace("Passive=40,Critical=75","Passive=42,Critical=81"));
        var (_,hunter)=Spawn(hunterRules,"O5-A",1);
        Equal(42,hunter.ExecuteLowPercent,"execute first threshold");
        Equal(81,hunter.ExecuteCriticalPercent,"execute second threshold");
        Equal("补刀两档增伤改为42%和81%、生命+110%、攻击+120%",hunterRules.Evolutions["O5"][0].Tiers[0].Bonus,"execute description");

        Equal(269,hunter.MaxHp,"passive keeps its extra parameter and adds health");
        Equal(42,hunter.Attack,"passive route adds attack");
        foreach (var (route,cost,hp,attack) in new[]{
            ("H1-A",700,1024,38),("H4-A",850,583,78),("O1-A",650,855,94),
            ("H5-A",820,665,110),("H5-B",820,686,117),("H6-B",910,772,113),("E1-B",570,411,49),
            ("E4-A",490,318,37),("E4-B",490,264,28),("E6-A",880,918,61),
            ("O3-A",600,769,55),("O6-B",820,853,92),("O7-A",1230,1296,90),
            ("O5-A",450,550,56),("E5-A",820,866,100)})
        {
            var (match,unit)=Spawn(rules,route,rules.Evolutions[route[..2]].Single(r=>r.Id==route).Tiers.Count);
            Equal(cost,5000-match.GetSide(Side.Player).Gold,route+" full investment");
            Equal(hp,unit.MaxHp,route+" full health");
            Equal(attack,unit.Attack,route+" full attack");
        }
        var (_,wolf)=Spawn(rules,"O1-B",3);
        Equal(884,wolf.MaxHp,"speed route gains cumulative health once");

        var (front,baseWarrior)=Spawn(rules,"H1-A",0);
        var gunner=Add(front,rules,"H6",11);
        var field=new Battlefield(rules,front.Sides,(_,_)=>{},(_,_)=>{});
        field.Damage(gunner,baseWarrior,gunner.Definition.Attack,1);
        Equal(200,baseWarrior.Hp,"53 damage after penetration consumes the 23 point shield");
        var tauren=Add(front,rules,"O2",10.5,Side.Player);
        field.Damage(gunner,tauren,100,1);
        Equal(-12,tauren.Sum(Taken),"taunt damage reduction");
        var (charge,rider)=Spawn(rules,"H3-A",0);
        var victim=Add(charge,rules,"H4",10.1);
        charge.Advance(25);
        Equal(21,victim.MaxHp-victim.Hp,"base charge deals 150 percent against light armor");
        Equal(charge.NowMs+600,victim.Effect("破阵眩晕",Stun)!.End,"charge stun duration");

        var (battle,warrior)=Spawn(rules,"H1-A",1);
        True(Math.Abs(Battlefield.MeleeReach(warrior)-80d/3)<1e-10,"scaled melee contact");
        var (_,fairy)=Spawn(rules,"E4-B",1);
        Equal((174,27),(fairy.MaxHp,fairy.Attack),"first tier burst fairy");
        var (_,dewFairy)=Spawn(rules,"E4-A",1);
        Equal((198,31),(dewFairy.MaxHp,dewFairy.Attack),"first tier dew fairy");
        True(Math.Abs(fairy.Definition.Reach-(3.8*2/3+.33))<1e-10,"flower reach bonus");
        var edge=Add(battle,rules,"H4",10+1.4*2/3);
        var outside=Add(battle,rules,"H4",edge.Position.X+.001);
        True(battle.BuySpell(Side.Player,SpellKind.Lightning,out _),"buy lightning");
        True(battle.CastSpell(Side.Player,SpellKind.Lightning,warrior.Position,out _),"cast on radius boundary");
        True(edge.Hp<edge.MaxHp && outside.Hp==outside.MaxHp,"lightning includes only the scaled radius");

        var routes=rules.Evolutions.Values.SelectMany(x=>x).ToArray();
        Equal(13,routes.Count(r=>r.Tiers.Count==1),"single upgrades");
        Equal(26,routes.Count(r=>r.Tiers.Count==2),"two upgrades");
        Equal(3,routes.Count(r=>r.Tiers.Count==3),"three upgrades");
        foreach (var pair in rules.Evolutions.Values)
            Equal(pair[0].Tiers.Sum(t=>t.Price),pair[1].Tiers.Sum(t=>t.Price),pair[0].Id+" full investment");
        Equal(770,rules.Evolutions["O2"][0].Tiers.Single().Price,"tauren single tier price");
        Equal(1050,rules.Evolutions["E7"][0].Tiers.Single().Price,"wind single tier price");
        foreach (var route in routes)
        for (int tier=1;tier<=route.Tiers.Count;tier++)
        {
            var (game,a)=Spawn(rules,route.Id,tier);
            var skill=route.Tiers[tier-1];
            var previous=tier==1 ? a.BaseDefinition : route.Tiers[tier-2].ApplyBear(a.BaseDefinition);
            var grown=skill.ApplyBear(a.BaseDefinition);
            True(grown.MaxHp>previous.MaxHp && grown.Attack>previous.Attack,skill.Id+" improves both stats");
            Equal(5000-a.Definition.Cost-route.Tiers.Take(tier).Sum(x=>x.Price),game.GetSide(a.Side).Gold,skill.Id+" cost");
            if (tier==route.Tiers.Count) True(!game.Evolve(a.Side,1,route.Id,tier+1,out _),skill.Id+" cap");
            for (int i=0;i<tier-1;i++) a.Ready[i]=long.MaxValue;
            a.Hp=a.MaxHp/3;
            var t=Add(game,rules,"H7",skill.Id is "O1-B1" or "O1-B2"?12:10.15);
            t.Hp=600;
            t.BloodMarkUntil=long.MaxValue;
            t.Grant("流血",Bleed,2,game.NowMs,5000,a);
            string extra=skill.Id=="E4-B2"?"H4":"H3";
            Add(game,rules,extra,t.Position.X+.1);
            Add(game,rules,extra,t.Position.X+.2);
            for (int i=0;i<2;i++)
            {
                var friend=Add(game,rules,"H3",9.5-i*.65,Side.Player);
                friend.Hp=500;
                friend.Grant("图腾",Rate,20,game.NowMs,5000,a);
            }
            if (skill.Id=="E4-B2")
            {
                a.NextCast=long.MaxValue;
                a.NextAttackMs=0;
                game.Advance(850);
                a.NextAttackMs=long.MaxValue;
                a.NextCast=0;
            }
            if (skill.Id=="H6-A1") t.RuntimeArmor=25;
            game.Advance(25);
            if (skill.CooldownMs==0)
            {
                Equal(0L,a.NextCast,skill.Id+" passive does not spend cast interval");
                continue;
            }
            Equal(skill.Name,a.LastSkill,skill.Id+" valid cast");
            Equal(game.NowMs+1000,a.NextCast,skill.Id+" cast interval");
            Equal(game.NowMs+skill.CooldownMs,a.Ready[tier-1],skill.Id+" independent cooldown");
        }
        RangedGrowth(rules);
        CrowdControl(rules);
        Flowers(rules);
        Guards(rules);
        Frost(rules);
        Thunder(rules);
        Periodic(rules);
        Events(rules);
        HitCounters(rules);
        Console.WriteLine("v0.7 evolution checks passed");
    }

    private static void RangedGrowth(RuleConfig rules)
    {
        var (game,gunner)=Spawn(rules,"H6-A",1);
        var target=Add(game,rules,"H4",11);
        var field=new Battlefield(rules,game.Sides,(_,_)=>{},(_,_)=>{});
        void Hit(int tier,int extraHealth,int expected)
        {
            target.Tier=tier;
            target.Hp=target.MaxHp=target.BaseDefinition.MaxHp+extraHealth;
            field.BasicHit(gunner,target,50,1);
            Equal(expected,target.MaxHp-target.Hp,"full tier shot against "+extraHealth+" extra HP");
        }
        Hit(0,0,60);
        Hit(1,500,72);
        Hit(2,2000,78);
        var (partial,archer)=Spawn(rules,"H4-A",1);
        var enemy=Add(partial,rules,"H4",11);
        enemy.Tier=1;
        enemy.RuntimeArmor=0;
        new Battlefield(rules,partial.Sides,(_,_)=>{},(_,_)=>{}).BasicHit(archer,enemy,100,1);
        Equal(120,enemy.MaxHp-enemy.Hp,"unfinished ranged route gets no bonus");
    }

    private static void CrowdControl(RuleConfig rules)
    {
        var (game,tank)=Spawn(rules,"O2-A",1);
        var attackers=Enumerable.Range(0,5).Select(i=>Add(game,rules,"H4",10.1+i*.2)).ToArray();
        var field=new Battlefield(rules,game.Sides,(_,_)=>{},(_,_)=>{});
        field.Damage(attackers[0],tank,20,1);
        field.Damage(attackers[0],tank,20,1);
        True(attackers.Take(4).All(x=>x.HitsTaken==1 && x.TauntTargetId==tank.Id),"taunt retaliates once per cooldown");
        Equal(0,attackers[4].HitsTaken,"taunt retaliation target limit");

        var (wall,warrior)=Spawn(rules,"H1-A",2);
        var hit=new Battlefield(rules,wall.Sides,(_,_)=>{},(_,_)=>{});
        hit.Step(wall.NowMs,0);
        hit.Damage(null,warrior,1,1);
        int shield=warrior.TotalShield;
        wall.Advance(5999);
        Equal(shield,warrior.TotalShield,"shield cannot refresh early");
        wall.Advance(1);
        Equal(shield+102,warrior.TotalShield,"periodic shield after first damage");

        var (rage,berserker)=Spawn(rules,"O1-A",2);
        berserker.Hp=berserker.MaxHp/2;
        Add(rage,rules,"H4",10.1);
        rage.Advance(25);
        Equal(55,berserker.BloodRageAttackPercent,"blood rage attack bonus");
        Equal(128,berserker.TotalShield,"last stand shields 15 percent");
        Equal(25,berserker.Sum(Rate),"last stand attack speed");

        foreach (var (tier,shieldHp) in new[]{(1,73),(3,135)})
        {
            var (sprint,runner)=Spawn(rules,"O1-B",tier);
            Add(sprint,rules,"H4",13);
            sprint.Advance(25);
            Equal(shieldHp,runner.TotalShield,"sprint shield scales up to 135");
            Equal(sprint.NowMs+4000,runner.Effect("O1-B1",Shield)!.End,"sprint shield duration");
        }
        foreach (var (distance,expected) in new[]{(4.0,200),(4.01,135)})
        {
            var (rush,leader)=Spawn(rules,"O1-B",3);
            Add(rush,rules,"H4",13);
            Add(rush,rules,"H4",10+distance);
            rush.Advance(25);
            Equal(expected,leader.TotalShield,"sprint adds 65 above the cap only within four tiles");
            Equal(rush.NowMs+4000,leader.Effect("O1-B1",Shield)!.End,"group sprint shield duration");
        }
        var (pounce,leaper)=Spawn(rules,"O1-B",2);
        var target=Add(pounce,rules,"H4",11.5);
        target.RuntimeArmor=0;
        pounce.Advance(25);
        Equal(65,target.MaxHp-target.Hp,"pounce deals 115 percent");

        foreach (var (distance,packShield) in new[]{(2.0,300),(2.01,30)})
        {
            var (battle,runner)=Spawn(rules,"O1-B",3);
            Add(battle,rules,"H4",10.1).Hp=1;
            Add(battle,rules,"H4",11.5);
            Add(battle,rules,"H4",10+distance);
            battle.Advance(25);
            Equal(packShield,runner.TotalShield,"clear path counts nearby enemies before damage");
            Equal(battle.NowMs+3000,runner.Effect("O1-B3",Shield)!.End,"clear path shield duration");
        }

        var (pack,wolf)=Spawn(rules,"O1-B",3);
        var prey=Add(pack,rules,"H4",10.1);
        prey.Hp=1;
        wolf.Hp=100;
        var hunt=new Battlefield(rules,pack.Sides,(_,_)=>{},(_,_)=>{});
        hunt.BasicHit(wolf,prey,100,1);
        hunt.FlushHealing();
        Equal(206,wolf.Hp,"wolf kill heals 12 percent");
        Equal(25,wolf.Sum(Rate),"wolf kill boosts attack speed");
    }

    private static void Flowers(RuleConfig rules)
    {
        var (game,fairy)=Spawn(rules,"E4-A",0);
        Equal((120,20),(fairy.MaxHp,fairy.Attack),"base fairy");
        var second=Add(game,rules,"E4",10,Side.Player);
        var enemy=Add(game,rules,"H4",11);
        var field=new Battlefield(rules,game.Sides,(_,_)=>{},(_,_)=>{});
        fairy.Hp=30;
        void Attack(SoldierState source)
        {
            field.BasicHit(source,enemy,100,1);
            field.FlushHealing();
        }
        Attack(fairy);
        Attack(second);
        Attack(fairy);
        Equal(30,fairy.Hp,"different fairies do not share seeds");
        int before=enemy.Hp;
        Attack(fairy);
        Equal(90,fairy.Hp,"third hit heals a nearby caster");
        Equal(5,enemy.HitsTaken,"basic hit and one bloom");
        True(before-enemy.Hp>100,"bloom deals extra damage");
        field.Step(4000,25);
        Attack(second);
        Attack(second);
        Equal(7,enemy.HitsTaken,"expired seeds cannot bloom");

        var (garden,dew)=Spawn(rules,"E4-A",2);
        var weak=Add(garden,rules,"H4",10.4,Side.Player);
        var ally=Add(garden,rules,"H4",10.6,Side.Player);
        weak.Hp=500;
        ally.Hp=1000;
        garden.Advance(25);
        Equal("花海庇护",dew.LastSkill,"garden starts with two wounded allies");
        garden.Advance(999);
        Equal(500,weak.Hp,"no immediate tick");
        garden.Advance(4001);
        Equal(540,weak.Hp,"five garden ticks");
        True(!garden.Zones.Any(),"garden expires after final heal");
        var foe=Add(garden,rules,"H4",11);
        var attacks=new Battlefield(rules,garden.Sides,(_,_)=>{},(_,_)=>{});
        for (int i=0;i<3;i++) attacks.BasicHit(dew,foe,100,1);
        attacks.FlushHealing();
        Equal(620,weak.Hp,"dew replaces normal heal");
        Equal(1120,ally.Hp,"dew heals two");
        Equal(15,weak.TotalShield,"low health receives petal shield");
        Equal(0,ally.TotalShield,"no shield above threshold");

        var gardenField=new Battlefield(rules,garden.Sides,(_,_)=>{},(_,_)=>{});
        dew.NextCast=dew.Ready[1]=0;
        gardenField.AutoCast(dew,null,null);
        var protectedAlly=Add(garden,rules,"H4",9,Side.Player);
        protectedAlly.Hp=1000;
        int reduced=Combat.ResolveHit(100,AttackType.Pierce,ArmorType.Light,5,rules,.9).Damage;
        Equal(reduced,gardenField.Damage(foe,protectedAlly,100,1),"garden reduces incoming damage");
        for (int i=0;i<12;i++) gardenField.BasicHit(dew,foe,10,1);
        gardenField.FlushHealing();
        Equal(1000-reduced+15,protectedAlly.Hp,"only three garden surges outside bloom radius");

        var (spread,burst)=Spawn(rules,"E4-B",1);
        var direct=Add(spread,rules,"H4",11);
        var edge=Add(spread,rules,"H4",12);
        var far=Add(spread,rules,"H4",12.01);
        var blasts=new Battlefield(rules,spread.Sides,(_,_)=>{},(_,_)=>{});
        for (int i=0;i<9;i++) blasts.BasicHit(burst,direct,100,1);
        Equal(2,edge.Effect("花种")!.Power,"spread stops at two seeds");
        Equal(3,edge.HitsTaken,"splash does not chain");
        Equal(0,far.HitsTaken,"splash radius is one tile");

        var (volley,bloom)=Spawn(rules,"E4-B",2);
        var main=Add(volley,rules,"H4",11);
        var nearby=Add(volley,rules,"H4",11.5);
        bloom.NextAttackMs=0;
        volley.Advance(625);
        Equal(1,main.HitsTaken,"volley waits for second seed to land");
        volley.Advance(100);
        bloom.NextAttackMs=long.MaxValue;
        Equal("万花齐放",bloom.LastSkill,"two seeds unlock volley");
        Equal(2,main.HitsTaken,"volley waits for projectile arrival");
        volley.Advance(200);
        Equal(4,main.HitsTaken,"one flower shot and one detonation");
        int MagicHit(double scale)=>Combat.ResolveHit(bloom.Attack,AttackType.Magic,ArmorType.Light,5,rules,scale).Damage;
        Equal(3*MagicHit(1)+MagicHit(1.8),main.MaxHp-main.Hp,"two seeds add 60% to the detonation");
        Equal(2,nearby.HitsTaken,"splash and unseeded shot");
        Equal(2,bloom.Hits,"flower shots do not count as basic attacks");
        True(!nearby.Active("花种") && !main.Active("花种"),"detonation consumes without spreading");
    }

    private static void Guards(RuleConfig rules)
    {
        foreach (int tier in new[]{1,2})
        {
            var (game,king)=Spawn(rules,"H2-B",tier);
            var enemy=Add(game,rules,"H6",11);
            var army=game.GetSide(Side.Player);
            game.Advance(25);
            var guards=army.Soldiers.Values.Where(s=>s.King==king).ToArray();
            Equal(tier,guards.Length,"guard count");
            Equal(1,army.Spawned,"guards excluded from wave count");
            var guard=guards[0];
            Equal(tier==1?247:656,guard.MaxHp,"guard health");
            Equal(tier==1?8:19,guard.Attack,"guard attack");
            Equal(tier==1?9:14,guard.CurrentArmor,"guard armor");
            Equal(tier==1?.8:1,guard.Rate,"guard rate");
            var field=new Battlefield(rules,game.Sides,(_,_)=>{},(_,_)=>{});
            int incoming=Combat.ResolveHit(300,enemy.Definition.AttackType,king.Definition.ArmorType,king.CurrentArmor-15,rules).Damage;
            field.Damage(enemy,king,300,1);
            Equal(incoming,guard.MaxHp-guard.Hp+king.MaxHp-king.Hp,"no second armor calculation");
            Equal((int)Math.Floor(incoming*.2+.5),guard.MaxHp-guard.Hp,"share");
            king.NextCast=long.MaxValue;
            king.Ready[0]=999999;
            if (tier==2)
            {
                field.Damage(enemy,guard,99999,1);
                Equal(0L,king.Ready[0],"guard death refreshes recruitment");
            }
            foreach (var g in guards) g.HoldUntilMs=g.NextAttackMs=long.MaxValue;
            game.Advance(10000);
            Equal(1,army.Soldiers.Count,"guard lifetime");
            Equal(0,game.CombatEvents.Count,"no guard expiration reward");
        }
    }

    private static void Frost(RuleConfig rules)
    {
        var (game,mage)=Spawn(rules,"H5-B",1);
        var t=Add(game,rules,"H4",11);
        game.Advance(25);
        Equal(15,t.Sum(Slow),"first frost");
        game.Advance(6000);
        Equal(30,t.Sum(Slow),"second frost");
        game.Advance(6000);
        True(t.Has(Root) && !t.Has(Slow) && !t.Has(Magic) && t.Sum(Armor)==0,"third frost converts without vulnerability");
        game.Advance(1500);
        True(!t.Has(Root),"frost root expires");
        var (forest,_)=Spawn(rules,"H5-B",2);
        var first=Add(forest,rules,"H4",11);
        var second=Add(forest,rules,"H4",11.5);
        first.Grant("霜痕",Slow,30,forest.NowMs,8000);
        forest.Advance(25);
        True(first.Has(Root) && first.Sum(Rate)==-25 && second.Sum(Slow)==15,"forest resolves each pillar independently");
    }

    private static void Thunder(RuleConfig rules)
    {
        foreach (var route in new[]{"H7-A","H7-B"})
        {
            var (game,rider)=Spawn(rules,route,1);
            var t=Add(game,rules,"H4",11);
            game.Advance(25);
            long start=game.NowMs;
            True(rider.Charged,"charged on cast");
            if (route=="H7-A") Equal(351,rider.TotalShield,"shield rounded");
            else Equal(11.5,t.Position.X,"initial knockback");
            rider.NextAttackMs=0;
            for (int i=1;i<=6;i++)
            {
                game.Advance(25);
                var shot=game.Shots.Single();
                game.Advance(shot.Arrival-game.NowMs);
                Equal(i%3==0,rider.Charged,"every third primary hit charges");
                rider.NextAttackMs=0;
            }
            rider.NextAttackMs=long.MaxValue;
            Equal(start+12000,rider.Ready[0],"refresh preserves cooldown");
            Equal(start+1000,rider.NextCast,"refresh preserves cast interval");
            if (route=="H7-B") True(rider.ThunderEnd>start+6000 && t.Position.X==12.5,"ball refreshes at original point");
            game.Advance(rider.ThunderEnd-game.NowMs);
            True(!rider.Charged && rider.TotalShield==0 && rider.ThunderHits==0,"thunder ends");
        }
    }

    private static void Periodic(RuleConfig rules)
    {
        var (game,priest)=Spawn(rules,"E5-A",2);
        var ally=Add(game,rules,"H4",9,Side.Player);
        var other=Add(game,rules,"H4",11,Side.Player);
        ally.Hp=other.Hp=500;
        long next=priest.BaseHealReadyAt;
        game.Advance(25);
        Equal(825,ally.Hp,"full moon plus immediate moon");
        Equal(25,ally.TotalShield,"full moon shield");
        Equal(next,priest.BaseHealReadyAt,"extra moon preserves timer");
        var (totems,shaman)=Spawn(rules,"O6-A",1);
        var friend=Add(totems,rules,"H4",9,Side.Player);
        Add(totems,rules,"H4",11,Side.Player);
        long at=shaman.TotemReadyAt;
        totems.Advance(6999);
        True(!friend.Active("图腾"),"no early totem");
        totems.Advance(1);
        Equal(totems.NowMs,at,"first totem after seven seconds");
        Equal(at+10000,shaman.TotemReadyAt,"extra totem preserves timer");
        Equal(at+9000,friend.Effect("图腾",Rate)!.End,"totem duration");
        Equal(35,friend.TotalShield,"ancestral shield");
    }

    private static void HitCounters(RuleConfig rules)
    {
        var (game,fighter)=Spawn(rules,"H1-B",2);
        var target=Add(game,rules,"H4",10.15);
        var other=Add(game,rules,"H4",10.5);
        var field=new Battlefield(rules,game.Sides,(_,_)=>{},(_,_)=>{});
        target.RuntimeArmor=other.RuntimeArmor=0;
        target.Hp=target.MaxHp=5000;
        for (int i=1;i<=5;i++)
        {
            int before=target.Hp;
            for (int hit=0;hit<3;hit++) field.BasicHit(fighter,target,100,1);
            Equal(400+Math.Min(3,i-1)*20,before-target.Hp,"slash scales to 160%");
            Equal(3*i,fighter.Hits,"additional strikes do not advance the counter");
            Equal(2000-100*i,other.Hp,"one sweep per slash");
            Equal(-20,other.Sum(Rate),"sweep refreshes instead of stacking");
        }
        var (arrows,archer)=Spawn(rules,"H4-B",2);
        var enemy=Add(arrows,rules,"H4",11);
        archer.Ready[0]=long.MaxValue;
        arrows.Advance(25);
        archer.NextAttackMs=0;
        arrows.Advance(1800);
        Equal(3,archer.Hits,"three rapid attacks");
        Equal(4,enemy.HitsTaken,"rapid third attack fires twice");

        var (combat,knight)=Spawn(rules,"H3-B",2);
        var primary=Add(combat,rules,"H4",13);
        var secondary=Add(combat,rules,"H4",13.2);
        secondary.Hp=1;
        combat.Advance(25);
        Equal(10d,knight.Position.X,"charge starts at the rider");
        for (int i=0;i<9;i++)
        {
            double previous=knight.Position.X;
            combat.Advance(25);
            True(knight.Moving && knight.Position.X>previous && knight.Position.X-previous<.4,"charge advances progressively");
            True(primary.Hp==primary.MaxHp && !primary.Has(Stun) && secondary.Alive,"no early impact");
        }
        combat.Advance(25);
        True(primary.Hp<primary.MaxHp && primary.Has(Stun),"charge hits on contact");
        True(!secondary.Alive && primary.Alive && knight.ChargeReadyAt==combat.NowMs,"splash kill refreshes charge");
    }

    private static void Events(RuleConfig rules)
    {
        foreach (var (tier,gap,expected) in new[]{(2,1.33,324),(2,1.34,0),(1,1.33,0)})
        {
            var (hunt,hunter)=Spawn(rules,"O7-A",tier);
            Add(hunt,rules,"H4",10.1);
            var other=Add(hunt,rules,"H4",10.1+gap);
            hunter.NextAttackMs=0;
            hunt.Advance(25);
            Equal(1,hunter.Hits,"first bat attack");
            Equal(expected,hunter.TotalShield,"blood pact checks nearby enemies around the first target");
            if (expected>0) Equal(hunt.NowMs+4000,hunter.Effect("O7-A2",Shield)!.End,"blood pact shield duration");
            hunter.Absorb(expected);
            other.Position=new Vec2(11,3);
            hunter.NextAttackMs=0;
            hunt.Advance(25);
            Equal(2,hunter.Hits,"second bat attack");
            Equal(0,hunter.TotalShield,"later hits cannot activate or renew the shield");
        }

        foreach (var (gap,shield) in new[]{(1.33,250),(1.34,0)})
        {
            var (battle,executor)=Spawn(rules,"O7-B",1);
            var marked=Add(battle,rules,"H4",10.15);
            marked.BloodMarkUntil=long.MaxValue;
            Add(battle,rules,"H4",marked.Position.X+gap);
            battle.Advance(25);
            Equal(battle.NowMs+8000,executor.Ready[0],"nonlethal execution cooldown");
            Equal(shield,executor.TotalShield,"execution checks enemies around the marked target");
            if (shield>0) Equal(battle.NowMs+4000,executor.Effect("O7-B1",Shield)!.End,"execution shield duration");
        }
        var (game,bat)=Spawn(rules,"O7-B",1);
        Equal(1536,bat.MaxHp,"execution bat health");
        Equal(114,bat.Attack,"execution bat attack");
        bat.Hp=100;
        var victim=Add(game,rules,"H4",10.15);
        victim.Hp=20;
        victim.BloodMarkUntil=long.MaxValue;
        game.Advance(25);
        True(!victim.Alive && bat.Ready[0]==0 && bat.NextCast>game.NowMs,"execution refreshes only its own cooldown");
        Equal(261,bat.Hp,"marked drain plus kill recovery");
        var (archers,archer)=Spawn(rules,"H4-B",3);
        for (int i=0;i<4;i++) Add(archers,rules,"H4",11+i*.5);
        archer.Ready[2]=archers.NowMs+1025;
        archers.Advance(25);
        long end=archer.RapidEnd;
        archers.Advance(1000);
        Equal(end+3000,archer.RapidEnd,"fan duration capped");
        var (bears,druid)=Spawn(rules,"E6-A",2);
        Equal(918,druid.MaxHp,"full giant bear route boosts human form");
        druid.Hp=100;
        bears.Advance(25);
        Equal(1428,druid.MaxHp,"bear growth replaces previous tier");
        Equal(92,druid.Attack,"bear attack");
    }
}
