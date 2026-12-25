using ClashOfKingdoms;
using static AssertEx;
using static ClashOfKingdoms.Modifier;

internal static class SkillChecks
{
    private sealed class Scene
    {
        public readonly Battlefield Field;
        public readonly SideState Blue = new(Side.Player,0), Red = new(Side.Computer,0);
        private readonly RuleConfig rules;
        public Scene(RuleConfig config)
        {
            rules = config;
            Field = new Battlefield(rules,new Dictionary<Side,SideState> { [Blue.Side]=Blue,[Red.Side]=Red },
                (_,_)=>{},(_,_)=>{});
        }
        public SoldierState Add(string id, bool enemy, double x)
        {
            var team = enemy ? Red : Blue;
            var unit = rules.Units[id];
            var s = new SoldierState(Blue.Soldiers.Count+Red.Soldiers.Count+1,team.Side,0,unit,new Vec2(x,3),2000,100);
            team.Soldiers.Add(s.Id,s);
            s.NextAttackMs=100000;
            s.HoldUntilMs=100000;
            return s;
        }
    }

    public static void Run(RuleConfig rules)
    {
        foreach (var route in rules.Evolutions.Values.SelectMany(x=>x))
        for (var i=0;i<route.Tiers.Count;i++)
        {
            var skill=route.Tiers[i];
            var s=new Scene(rules);
            var a=s.Add(route.Id[..2],false,10);
            a.Route=route;
            a.Tier=i+1;
            for(int j=0;j<i;j++) a.Ready[j]=99999;
            a.HoldUntilMs=0;
            s.Field.AutoCast(a,null,null);
            Equal("",a.LastSkill,skill.Id+" no valid condition");
            a.Hp=750;
            var f=s.Add("H1",false,10.4);
            f.Hp=500;
            f.Grant("冰",Slow,10,0,3000);
            var ally=s.Add("H2",false,10.7);
            ally.Hp=900;
            double d=skill.Id switch
            {
                "H3-B1" or "O1-B1" or "O1-B2"=>2.5,
                "H4-A1" or "E4-A1"=>2.7,
                "E2-A1"=>1.4,
                "E4-B3"=>3.4,
                _=>.7
            };
            var b=s.Add("H6",true,10+d);
            b.Hp=750;
            b.Shield=skill.Id=="H5-B2" ? 100 : 0;
            b.Grant("毒牙",Poison,8,0,3000,a);
            b.Grant("冰",Slow,10,0,3000);
            var c=s.Add("H3",true,10+d+.3);
            if (skill.Id=="E4-B3") a=new SoldierState(a.Id,a.Side,0,skill.Apply(a.Definition),a.Position,2000,100)
                { Route=route, Tier=i+1 };
            var target = d<=a.Definition.Reach ? b : null;
            s.Field.AutoCast(a,target,b);
            s.Field.FlushHealing();
            Equal(skill.Name,a.LastSkill,skill.Id+" cast selected");
            Equal((long)skill.CooldownMs,a.Ready[i],skill.Id+" independent cooldown");
            Equal(1000L,a.NextCast,skill.Id+" global interval");
            CheckEffect(skill.Id,a,b,c,f,ally,s.Field);
            a.LastSkill="";
            a.NextCast=0;
            s.Field.AutoCast(a,target,b);
            True(a.LastSkill!=skill.Name,skill.Id+" repeated inside cooldown");
            switch(skill.Id)
            {
                case "H5-A2":
                    a.Hp=0;
                    s.Field.Step(999,999);
                    Equal(750,b.Hp,"fire waits for first tick");
                    s.Field.Step(1000,1);
                    Equal(721,b.Hp,"24 fire plus 5 poison after caster dies");
                    break;
                case "H5-B2": Equal(0,b.TotalShield,"strip before hit"); break;
                case "E5-A2": Equal(545,f.Hp,"full moon heal"); break;
                case "O7-A3": Equal(1000L,b.Effects.First(x=>x.Kind==Poison).Next,"detonation preserves tick"); break;
                case "O3-A1": Equal(811,a.Hp,"leech actual damage"); break;
            }
        }
        Passives(rules);
        SpearContact(rules);
        Spells(rules);
        CoverAndPriority(rules);
        Console.WriteLine("Checked 100 active skills, 21 passives and five spells");
    }

    private static void CheckEffect(string id,SoldierState caster,SoldierState primary,SoldierState other,
        SoldierState wounded,SoldierState ally,Battlefield field)
    {
        void Damage(int first,int second=0)
        {
            Equal(first,750-primary.Hp,id+" first damage");
            Equal(second,2000-other.Hp,id+" second damage");
        }
        void Status(Modifier kind,int power,long end,params SoldierState[] targets)
        {
            foreach (var target in targets)
            {
                var effect=target.Effects.SingleOrDefault(e=>e.Kind==kind && (e.Name==id || kind==Poison));
                True(effect!=null && effect.Power==power && effect.End==end,id+" "+kind+" on "+target.Id);
            }
        }
        switch(id)
        {
            case "H1-A1": Status(Armor,15,3000,caster); break;
            case "H1-A2": Status(Shield,30,4000,caster,wounded); Equal(0,ally.TotalShield,id); break;
            case "H1-B1": Damage(90); break;
            case "H1-B2": Status(Rate,-20,2000,primary); break;
            case "H1-B3": Damage(113,72); break;
            case "H2-A1": Status(Shield,45,4000,caster); break;
            case "H2-A2": Status(Pierce,-30,4000,wounded,ally); break;
            case "H2-B1": Status(Shield,50,4000,wounded); Equal(0,ally.TotalShield,id); break;
            case "H2-B2": Damage(113); Status(Root,1,1500,primary); break;
            case "H3-A1": Status(Shield,60,4000,caster); break;
            case "H3-A2": Status(Taken,-20,3000,caster,wounded,ally); break;
            case "H3-B1": Status(Move,70,2000,caster); break;
            case "H3-B2": Damage(147,47); break;
            case "H3-B3": Damage(234); break;
            case "H4-A1": Damage(104); break;
            case "H4-A2": Damage(52); Status(Root,1,1500,primary); break;
            case "H4-B1": Damage(86); break;
            case "H4-B2": Status(Rate,30,3000,caster); break;
            case "H4-B3": Damage(87,64); break;
            case "H5-A1": Damage(40,68); break;
            case "H5-A2":
                var fire=field.Fires.Single();
                True(fire.Center.Equals(primary.Position) && fire.Next==1000 && fire.End==3000,id);
                break;
            case "H5-B1": Damage(61); break;
            case "H5-B2": Damage(10); break;
            case "H5-B3": Damage(97); break;
            case "H6-A1": Status(Armor,-15,4000,primary); break;
            case "H6-A2": Damage(85,62); break;
            case "H6-B1": Damage(125); break;
            case "H6-B2": Damage(75,55); Status(Slow,35,2000,primary,other); break;
            case "H7-A1": Damage(37,62); break;
            case "H7-A2": Damage(52,88); Status(Rate,-15,2000,primary,other); break;
            case "H7-B1": Status(Shield,85,4000,wounded); Equal(0,ally.TotalShield,id); break;
            case "H7-B2": Damage(33,57); Status(Root,1,1000,primary,other); break;
            case "H7-B3": Status(Rate,25,4000,wounded,ally); break;
            case "E1-A1": Damage(113); Status(Armor,-8,3000,primary); break;
            case "E1-A2": Damage(226); Equal(750,caster.Hp,id); break;
            case "E1-B1": Status(Taken,-20,2000,caster); break;
            case "E1-B2": Damage(158); break;
            case "E1-B3": Damage(146,94); break;
            case "E2-A1": Status(Root,1,1500,primary); break;
            case "E2-A2": Damage(96,35); break;
            case "E2-B1": Status(Shield,45,4000,caster); break;
            case "E2-B2": Status(Rate,-25,3000,primary,other); break;
            case "E2-B3": Status(Armor,25,4000,caster,wounded,ally); break;
            case "E3-A1": Status(Regen,25,3000,caster); break;
            case "E3-A2": True(wounded.Hp==565 && ally.Hp==965 && caster.Hp==750,id); break;
            case "E3-B1": Status(Root,1,1500,primary,other); break;
            case "E3-B2": Status(Shield,110,5000,caster); break;
            case "E3-B3": Status(Magic,-35,4000,wounded,ally); break;
            case "E4-A1": Damage(113); break;
            case "E4-A2": Status(Pierce,20,4000,primary); break;
            case "E4-B1": Damage(52); Status(Slow,40,2000,primary); break;
            case "E4-B2": Damage(61,45); break;
            case "E4-B3": Damage(0,115); break;
            case "E5-A1": True(wounded.Hp==560 && ally.Hp==900,id); break;
            case "E5-A2": Status(Shield,25,3000,wounded,ally); Equal(945,ally.Hp,id); break;
            case "E5-B1": Status(Rate,20,3000,wounded,ally); break;
            case "E5-B2": True(!wounded.Has(Slow) && wounded.Hp==530 && ally.Hp==900,id); break;
            case "E5-B3": Status(Attack,20,4000,wounded,ally); break;
            case "E6-A1": Damage(0,143); break;
            case "E6-A2": Damage(79,62); break;
            case "E6-B1": Damage(55); break;
            case "E6-B2": Damage(46,78); Status(Rate,-25,3000,primary,other); break;
            case "E7-A1": Status(Slow,45,3000,primary,other); break;
            case "E7-A2": Damage(65); Status(Root,1,1500,primary); break;
            case "E7-B1": Damage(61,45); break;
            case "E7-B2": Status(Armor,-15,4000,primary); break;
            case "E7-B3": Damage(78,58); break;
            case "O1-A1": Damage(79); Status(Rate,-15,2000,primary); break;
            case "O1-A2": Status(Shield,25,3000,caster); Status(Rate,35,3000,caster); break;
            case "O1-B1": Status(Move,50,2000,caster); break;
            case "O1-B2": Damage(102); Status(Slow,30,2000,primary); break;
            case "O1-B3": Damage(90,58); Status(Shield,30,3000,caster); break;
            case "O2-A1": Status(Root,1,1500,primary); Status(Rate,-20,2000,primary); break;
            case "O2-A2": Damage(139); Status(Heal,-40,3000,primary); break;
            case "O2-B1": Status(Armor,25,4000,caster); break;
            case "O2-B2": Status(Shield,45,4000,caster,wounded); Equal(0,ally.TotalShield,id); break;
            case "O2-B3": Status(Rate,25,4000,wounded,ally); break;
            case "O3-A1": Damage(102); break;
            case "O3-A2": Damage(79,50); Equal(800,caster.Hp,id); break;
            case "O3-B1": Status(Armor,-15,4000,primary); break;
            case "O3-B2": Damage(136,58); break;
            case "O3-B3": Damage(192); Status(Rate,-30,3000,primary); break;
            case "O4-A1": Damage(62,40); Status(Slow,40,3000,primary,other); break;
            case "O4-A2": Damage(96,61); Status(Root,1,1000,primary,other); break;
            case "O4-B1": Status(Magic,-30,4000,caster); break;
            case "O4-B2": Status(Shield,160,5000,caster); break;
            case "O4-B3": Status(Taken,-25,4000,caster,wounded,ally); break;
            case "O5-A1": Damage(61); Status(Heal,-35,4000,primary); break;
            case "O5-A2": Damage(139); break;
            case "O5-B1": Damage(70); Status(Slow,40,2000,primary); break;
            case "O5-B2": Damage(96,38); break;
            case "O6-A1": Status(Armor,-15,4000,other); break;
            case "O6-A2": Status(Heal,-45,4000,primary,other); break;
            case "O6-B1": Status(Rate,20,3000,wounded,ally); break;
            case "O6-B2": Status(Attack,15,3000,wounded,ally); True(wounded.Hp==545 && ally.Hp==945,id); break;
            case "O7-A1": Status(Poison,8,3000,other); break;
            case "O7-A2": Status(Magic,15,4000,primary,other); break;
            case "O7-A3": Damage(66); break;
            case "O7-B1": Status(Shield,70,4000,caster); break;
            case "O7-B2": Status(Pierce,-30,4000,caster,wounded,ally); break;
            default: throw new InvalidOperationException(id);
        }
    }

    private static void Passives(RuleConfig rules)
    {
        foreach (var id in rules.Units.Keys)
        {
            var s=new Scene(rules);
            var a=s.Add(id,false,10);
            var b=s.Add(id=="E6" ? "H3" : "H4",true,14);
            var c=s.Add("H4",true,id=="O4" ? 11 : 14.2);
            var f=s.Add("H4",false,10.5);
            f.Hp=500;
            a.Hp=900;
            b.Hp=id=="O3" ? 1 : 600;
            int hits=id is "H1" or "H4" or "H7" or "E5" or "O4" ? 3 : id=="E7" ? 2 : 1;
            int last=0;
            for (int i=0;i<hits;i++)
            {
                int previous=b.Hp;
                s.Field.BasicHit(a,b,100,1);
                last=previous-b.Hp;
            }
            s.Field.FlushHealing();
            switch (id)
            {
                case "H1": Equal(99,last,id); break;
                case "H2": s.Field.BasicHit(b,a,100,1); Equal(851,a.Hp,id); break;
                case "H3": Equal(114,last,id); break;
                case "H4": Equal(149,last,id); s.Field.BasicHit(a,c,100,1); Equal(1876,c.Hp,"switch"); break;
                case "H5": Equal(1963,c.Hp,id); break;
                case "H6": Equal(130,last,id); break;
                case "H7": Equal(1948,c.Hp,id); break;
                case "E1": Equal(99,last,id); break;
                case "E2": Equal(149,last,id); break;
                case "E3":
                    a.Hp=1010;
                    s.Field.BasicHit(b,a,100,1); s.Field.FlushHealing();
                    Equal(1193,a.Hp,id);
                    s.Field.BasicHit(b,a,500,1); s.Field.FlushHealing();
                    Equal(907,a.Hp,"heal once"); break;
                case "E4": Equal(149,last,id); break;
                case "E5": Equal(540,f.Hp,id); break;
                case "E6": Equal(120,last,id); break;
                case "E7": Equal(25,b.Sum(Slow),id); break;
                case "O1": Equal(95,last,id); break;
                case "O2": Equal(155,last,id); break;
                case "O3": Equal(935,a.Hp,id); break;
                case "O4": Equal(1966,c.Hp,id); break;
                case "O5": Equal(149,last,id); break;
                case "O6": Equal(105,last,id); Equal(0,b.CurrentArmor,id); break;
                case "O7":
                    s.Field.Step(750,750);
                    s.Field.BasicHit(a,b,100,1);
                    int before=b.Hp;
                    s.Field.Step(1000,250);
                    Equal(before-8,b.Hp,"refresh keeps poison cadence");
                    break;
                default: throw new Exception(id);
            }
        }
    }

    private static void SpearContact(RuleConfig rules)
    {
        foreach (bool close in new[]{false,true})
        {
            var scene=new Scene(rules);
            var spear=scene.Add("E2",false,10);
            spear.Route=rules.Evolutions["E2"].Single(x=>x.Id=="E2-A");
            spear.Tier=1;
            spear.HoldUntilMs=0;
            spear.NextAttackMs=0;
            var target=scene.Add("H4",true,close?10.2:11);
            for (int i=25;i<=1000 && spear.Hits==0;i+=25) scene.Field.Step(i,25);
            double gap=BattlefieldLayout.PixelX(target.Position.X)-BattlefieldLayout.PixelX(spear.Position.X);
            True(close ? gap<=40 : gap>40 && gap<46,"spear attacks at its actual reach");
            Equal(close?124:149,2000-target.Hp,"spear bonus outside sword reach only");
            Equal(!close,target.Has(Root),"spear root outside sword reach only");
        }
    }

    private static void CoverAndPriority(RuleConfig rules)
    {
        foreach (bool mirrored in new[]{false,true})
        {
            var s=new Scene(rules);
            var a=s.Add("H4",mirrored,mirrored?14:10);
            var b=s.Add("H1",!mirrored,mirrored?11.3:12.7);
            b.Grant("fixture",Armor,-10,0,5000);
            a.FirstHitPending=true;
            a.NextAttackMs=0;
            s.Field.Step(1,1);
            s.Field.Step(401,400);
            Equal(1875,b.Hp,"covered first arrow");
            s.Field.Step(1001,600);
            s.Field.Step(1401,400);
            Equal(1775,b.Hp,"second arrow");
        }
        var group=new Scene(rules);
        var user=group.Add("H1",false,10);
        user.Route=rules.Evolutions["H1"][1];
        user.Tier=3;
        group.Add("H2",true,10.21);
        group.Add("H2",true,10.24);
        group.Field.Step(1,1);
        Equal("回旋连斩",user.LastSkill,"highest eligible tier");
        group.Field.Step(1000,999);
        Equal(0L,user.Ready[1],"lower tier waits for interval");
        group.Field.Step(1001,1);
        Equal("挑剑",user.LastSkill,"retained lower tier");
        Equal(0,user.Hits,"active skills are not attacks");
    }

    private static void Spells(RuleConfig rules)
    {
        foreach(var spell in rules.Spells.Values)
        {
            var g=new GameController(rules);
            string[] deck={"H1","H2","H3","H4","H5","H6","H7"};
            g.ConfirmDeck(deck,Difficulty.Normal,out _);
            var side=Side.Player;
            g.SetDeckForTest(Side.Computer,deck);
            g.Build(spell.Friendly ? side : Side.Computer,"H3",new Cell(1,1),out _);
            var state=g.GetSide(side);
            var gold=state.Gold;
            var k=spell.Kind;
            True(!g.CastSpell(side,k,new Vec2(1,1),out _),"unowned");
            state.Gold=spell.Price-1;
            True(!g.BuySpell(side,k,out _) && !g.Owns(side,k),"unaffordable");
            state.Gold=gold;
            True(g.BuySpell(side,k,out _) && !g.BuySpell(side,k,out _),"single purchase");
            Equal(gold-spell.Price,state.Gold,spell.Name);
            g.Advance(35000);
            var x=g.GetSide(spell.Friendly ? side : Side.Computer).Soldiers.Values.Single();
            x.Hp=150;
            True(!g.CastSpell(side,k,new Vec2(12,1),out _) && g.Remaining(side,k)==0,"invalid target");
            True(g.CastSpell(side,k,x.Position,out _) && !g.CastSpell(side,k,x.Position,out _),"cast cooldown");
            Equal((long)spell.CooldownMs,g.Remaining(side,k),spell.Name);
            True(k switch {
                SpellKind.Lightning=>x.Hp==62, SpellKind.Heal=>x.Hp==220,
                SpellKind.Barrier=>x.TotalShield==85, SpellKind.Anthem=>Math.Abs(x.CurrentAttack-37.8)<1e-8,
                SpellKind.Frost=>Math.Abs(x.MoveRate(g.NowMs)-.32)<1e-8, _=>false },spell.Name);
            g.Advance(spell.DurationMs);
            True(x.TotalShield==0 && Math.Abs(x.MoveRate(g.NowMs)-.8)<1e-8 && x.CurrentAttack==28,"effects expire");
        }
    }
}
