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
            s.Add("H2",false,10.7).Hp=900;
            double d=skill.Id switch
            {
                "H3-B1" or "O1-B1" or "O1-B2"=>2.5,
                "H4-A1" or "E4-A1"=>4,
                "E2-A1"=>1.4,
                "E4-B3"=>5.3,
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
            bool changed = a.Effects.Count>0 || b.Effects.Count!=2 || b.Hp!=750 || c.Hp!=2000 || c.Effects.Count>0 ||
                f.Hp!=500 || f.Effects.Count!=1 || a.Hp!=750 || s.Field.Fires.Count>0;
            True(changed, skill.Id+" must apply an effect");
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
                case "H5-B2": Equal(0,b.TotalShield,"strip before hit"); Equal(740,b.Hp,"damage after strip"); break;
                case "E5-B2": True(!f.Has(Slow) && f.Hp==530,"cleanse and heal"); break;
                case "E5-A2": Equal(25,f.TotalShield,"full moon shield"); Equal(545,f.Hp,"full moon heal"); break;
                case "O7-A1": Equal(8,c.Sum(Poison),"copy host poison"); break;
                case "O7-A3": Equal(1000L,b.Effects.First(x=>x.Kind==Poison).Next,"detonation preserves tick"); break;
                case "O3-A1": Equal(811,a.Hp,"leech actual damage"); break;
            }
        }
        Passives(rules);
        Spells(rules);
        Console.WriteLine("Checked 100 active skills, 21 passives and five spells");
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
                SpellKind.Frost=>x.MoveRate(g.NowMs)==.4, _=>false },spell.Name);
            g.Advance(spell.DurationMs);
            True(x.TotalShield==0 && x.MoveRate(g.NowMs)==1 && x.CurrentAttack==28,"effects expire");
        }
    }
}
