#nullable enable
using System;
using System.Linq;
using static ClashOfKingdoms.Modifier;

namespace ClashOfKingdoms
{
internal sealed partial class Battlefield
{
    internal void AutoCast(SoldierState a, SoldierState? target, SoldierState? nearest)
    {
        if (a.Route == null || now < a.NextCast) return;
        for (int i=a.Tier-1; i>=0; i--)
        {
            if (now < a.Ready[i]) continue;
            var skill = a.Route.Tiers[i];
            if (!Cast(a, target, nearest, skill)) continue;
            a.Ready[i] = now + skill.CooldownMs;
            a.NextCast = now + 1000;
            a.LastSkill = skill.Name;
            a.LastCastMs = now;
            return;
        }
    }

    private bool Cast(SoldierState a, SoldierState? t, SoldierState? nearest, EvolutionTier skill)
    {
        var enemy = Enemy(a.Side);
        double range = a.Definition.Reach, power = a.CurrentAttack;
        bool engaged = t != null;
        bool Close(double r) => nearest != null && Distance(a,nearest)<=r*r;
        bool Ranged(SoldierState x) => x.Definition.Range == RangeClass.Ranged;
        bool Piercing(double r) => Nearby(enemy,a.Position,r,1,x=>x.Definition.AttackType==AttackType.Pierce).Any();
        bool Wounded(SoldierState x) => x.Hp < x.MaxHp;
        void Buff(SoldierState x, Modifier kind, int value, double seconds)
            => x.Grant(skill.Id,kind,value,now,(int)(seconds*1000));
        int Hit(SoldierState x,int pct,int pierce=0) => Damage(a,x,power,pct/100d,pierce);
        bool Self(Modifier kind,int value,double seconds) { Buff(a,kind,value,seconds); return true; }
        bool Main(int pct,int pierce=0)
        {
            if (t==null) return false;
            Hit(t,pct,pierce);
            return true;
        }
        bool Strike(int pct,Modifier kind,int value,double seconds)
        {
            if (t==null) return false;
            if (pct>0) Hit(t,pct);
            Buff(t,kind,value,seconds);
            return true;
        }
        bool Group(SoldierState[] group,Action<SoldierState> apply,int min=1)
        {
            if (group.Length<min) return false;
            foreach (var x in group) apply(x);
            return true;
        }
        bool Allies(double radius,int n,Action<SoldierState> apply,Func<SoldierState,bool>? filter=null,int min=1)
            => Group(Friends(a,radius,n,filter).ToArray(),apply,min);
        bool Aura(double radius,int n,Modifier kind,int value,double seconds)
        {
            Allies(radius,n,x=>Buff(x,kind,value,seconds));
            return Self(kind,value,seconds);
        }
        bool Area(double r,int n,Action<SoldierState> apply,int min=1,SoldierState? center=null)
            => Group(Nearby(enemy,center?.Position ?? a.Position,r,n).ToArray(),apply,min);
        bool Select(int n,Func<SoldierState,bool> where,Action<SoldierState> apply,Func<SoldierState,double>? order=null)
            => Group(Nearby(enemy,a.Position,range,n,where,order).ToArray(),apply);
        bool Cleave(int primary,double r,int n,int splash)
        {
            if (!Main(primary)) return false;
            foreach (var x in Nearby(enemy,t!.Position,r,n,x=>x!=t)) Hit(x,splash);
            return true;
        }
        bool Spread(Modifier kind,int value,int seconds)
        {
            if (t==null) return false;
            Buff(t,kind,value,seconds);
            foreach (var x in Nearby(enemy,t.Position,1.5,2,x=>x!=t)) Buff(x,kind,value,seconds);
            return true;
        }
        bool DoubleHit(SoldierState x,int pct) { Hit(x,pct); Hit(x,pct); return true; }
        bool Rally(double radius,int n,int pct,int seconds) => engaged &&
            Group(Nearby(a.Side,a.Position,radius,n,x=>x!=a && !Ranged(x)).ToArray(), x=>Buff(x,Rate,pct,seconds));
        bool Inspire(int n,Modifier kind,int pct,int seconds) => engaged &&
            Group(Nearby(a.Side,a.Position,3,n,x=>x!=a).ToArray(),x=>Buff(x,kind,pct,seconds));

        switch (skill.Id)
        {
            case "H1-A1": return engaged && Self(Armor,15,3);
            case "H1-A2": return a.Health<=.5 && Aura(2,1,Shield,30,4);
            case "H1-B1": return Main(80);
            case "H1-B2": return Strike(0,Rate,-20,2);
            case "H1-B3": return Area(1.5,3,x=>Hit(x,100),2);
            case "H2-A1": return Piercing(4) && Self(Shield,45,4);
            case "H2-A2": return Piercing(5) && Allies(2,3,x=>Buff(x,Pierce,-30,4));
            case "H2-B1": return Allies(2,1,x=>Buff(x,Shield,50,4),x=>x.Health<=.7);
            case "H2-B2": return Strike(100,Root,1,1.5);
            case "H3-A1": return Close(3) && Self(Shield,60,4);
            case "H3-A2": return a.Health<=.6 && Aura(2.5,2,Taken,-20,3);
            case "H3-B1": return !engaged && Close(4) && Self(Move,70,2);
            case "H3-B2": return Cleave(130,1,1,65);
            case "H3-B3": return t?.Health<=.4 && Main(180,20);
            case "H4-A1": return t!=null && Distance(a,t)>=RangedDistanceSquared(4) && Main(120);
            case "H4-A2": return Strike(60,Root,1,1.5);
            case "H4-B1": return t!=null && DoubleHit(t,50);
            case "H4-B2": return engaged && Self(Rate,30,3);
            case "H4-B3": return Area(range,3,x=>Hit(x,100),2);
            case "H5-A1": return engaged && Area(1.5,3,x=>Hit(x,65),2,t);
            case "H5-A2":
                if (t==null) return false;
                fires.Add(new FireZone(a,t.Position,power,now+1000,now+3000));
                return true;
            case "H5-B1": return Main(100);
            case "H5-B2": return Select(1,x=>x.TotalShield>0,x=> { x.Absorb(80); Hit(x,50); });
            case "H5-B3": return Main(160,t?.Definition.ArmorType==ArmorType.Heavy ? 20 : 0);
            case "H6-A1": return Select(1,x=>x.CurrentArmor>=15,x=>Buff(x,Armor,-15,4));
            case "H6-A2": return Cleave(85,1.5,1,85);
            case "H6-B1": return Main(125);
            case "H6-B2": return Area(2,3,x=> { Hit(x,75); Buff(x,Slow,35,2); });
            case "H7-A1": return engaged && Area(2,3,x=>Hit(x,60),2,t);
            case "H7-A2": return engaged && Area(2,4,x=> { Hit(x,85); Buff(x,Rate,-15,2); },1,t);
            case "H7-B1": return Allies(3,1,x=>Buff(x,Shield,85,4),Wounded);
            case "H7-B2": return Area(2,3,x=> { Hit(x,55); Buff(x,Root,1,1); });
            case "H7-B3": return Inspire(3,Rate,25,4);

            case "E1-A1": return Strike(100,Armor,-8,3);
            case "E1-A2":
                if (t==null || t.Health>=.5) return false;
                Hit(t,200);
                if (!t.Alive) Restore(a,35);
                return true;
            case "E1-B1": return Close(3) && Self(Taken,-20,2);
            case "E1-B2": return t!=null && DoubleHit(t,70);
            case "E1-B3": return Area(1.5,3,x=>DoubleHit(x,65),2);
            case "E2-A1": return t!=null && AtSpearRange(a,t) && Strike(0,Root,1,1.5);
            case "E2-A2": return Cleave(110,1,2,55);
            case "E2-B1": return engaged && Self(Shield,45,4);
            case "E2-B2": return Area(1.5,2,x=>Buff(x,Rate,-25,3));
            case "E2-B3": return a.Health<=.6 && Aura(2,2,Armor,25,4);
            case "E3-A1": return a.Health<=.7 && Self(Regen,25,3);
            case "E3-A2": return Allies(3,3,x=>Restore(x,65),Wounded,2);
            case "E3-B1": return Area(2,3,x=>Buff(x,Root,1,1.5));
            case "E3-B2": return a.Health<=.75 && Self(Shield,110,5);
            case "E3-B3": return Allies(3,3,x=>Buff(x,Magic,-35,4),x=>x.Health<=.6);
            case "E4-A1": return t!=null && Distance(a,t)>=RangedDistanceSquared(4) && Main(130);
            case "E4-A2": return Strike(0,Pierce,20,4);
            case "E4-B1": return Strike(60,Slow,40,2);
            case "E4-B2": return Area(range,3,x=>Hit(x,70),2);
            case "E4-B3": return Select(1,x=>Distance(a,x)>=RangedDistanceSquared(5),x=>Hit(x,180),x=>-Distance(a,x));
            case "E5-A1": return Allies(4,1,x=>Restore(x,60),x=>x.Health<=.65);
            case "E5-A2": return Allies(4,3,x=> { Restore(x,45); Buff(x,Shield,25,3); },Wounded,2);
            case "E5-B1": return Inspire(2,Rate,20,3);
            case "E5-B2": return Allies(4,2,x=>
                { x.Effects.RemoveAll(e=>e.Kind is Slow or Root); Restore(x,30); },x=>x.Has(Slow)||x.Has(Root));
            case "E5-B3": return Inspire(3,Attack,20,4);
            case "E6-A1": return Select(1,x=>x.Definition.ArmorType==ArmorType.Heavy,x=>Hit(x,110,25));
            case "E6-A2": return Cleave(130,1.5,2,60);
            case "E6-B1": return Select(1,Ranged,x=>Hit(x,90),x=>-Distance(a,x));
            case "E6-B2": return engaged && Area(1.5,3,x=> { Hit(x,75); Buff(x,Rate,-25,3); },1,t);
            case "E7-A1": return Spread(Slow,45,3);
            case "E7-A2": return Select(2,x=>x.Has(Slow),x=> { Hit(x,75); Buff(x,Root,1,1.5); });
            case "E7-B1": return Cleave(70,1,1,70);
            case "E7-B2": return Strike(0,Armor,-15,4);
            case "E7-B3": return engaged && Area(2,4,x=>Hit(x,90),2,t);

            case "O1-A1": return Strike(70,Rate,-15,2);
            case "O1-A2": return engaged && a.Health<=.5 && Self(Shield,25,3) && Self(Rate,35,3);
            case "O1-B1": return !engaged && Close(5) && Self(Move,50,2);
            case "O1-B2":
                if (engaged || !Close(3)) return false;
                Hit(nearest!,90);
                Buff(nearest!,Slow,30,2);
                return true;
            case "O1-B3": return engaged && Area(1.5,3,x=>Hit(x,80)) && Self(Shield,30,3);
            case "O2-A1": return Group(Nearby(enemy,a.Position,3,1,Ranged).ToArray(),
                x=> { Buff(x,Root,1,1.5); Buff(x,Rate,-20,2); });
            case "O2-A2": return t!=null && Ranged(t) && Strike(160,Heal,-40,3);
            case "O2-B1": return Close(3) && Self(Armor,25,4);
            case "O2-B2": return Allies(2,1,x=>Buff(x,Shield,45,4),Wounded) && Self(Shield,45,4);
            case "O2-B3": return Rally(2,3,25,4);
            case "O3-A1":
                if (t==null) return false;
                Restore(a,Hit(t,90)*.6);
                return true;
            case "O3-A2": return engaged && a.Health<=.5 && Area(1.5,3,x=> { Hit(x,70); Restore(a,25); });
            case "O3-B1": return Strike(0,Armor,-15,4);
            case "O3-B2": return Cleave(120,1,1,80);
            case "O3-B3": return t?.Health<=.5 && Strike(170,Rate,-30,3);
            case "O4-A1": return Area(2,4,x=> { Hit(x,55); Buff(x,Slow,40,3); },2);
            case "O4-A2": return engaged && Area(1.8,4,x=> { Hit(x,85); Buff(x,Root,1,1); },1,t);
            case "O4-B1": return Close(3) && Self(Magic,-30,4);
            case "O4-B2": return a.Health<=.65 && Self(Shield,160,5);
            case "O4-B3": return a.Health<=.4 && Aura(2,3,Taken,-25,4);
            case "O5-A1": return Strike(70,Heal,-35,4);
            case "O5-A2": return Select(1,x=>x.Health<=.4,x=>Hit(x,160),x=>x.Health);
            case "O5-B1": return Strike(80,Slow,40,2);
            case "O5-B2": return Cleave(110,1.5,2,60);
            case "O6-A1": return Select(1,x=>x.CurrentArmor>=10,x=>Buff(x,Armor,-15,4),x=>-x.CurrentArmor);
            case "O6-A2": return Spread(Heal,-45,4);
            case "O6-B1": return Rally(3,3,20,3);
            case "O6-B2": return Allies(3,2,x=> { Restore(x,45); Buff(x,Attack,15,3); },x=>x.Health<=.6);
            case "O7-A1":
                var host = Nearby(enemy,a.Position,range,1,x=>x.Has(Poison)).FirstOrDefault();
                if (host==null) return false;
                int poison = host.Sum(Poison);
                return Group(Nearby(enemy,host.Position,1.5,2,x=>x!=host).ToArray(),
                    x=>x.Grant("毒牙",Poison,poison,now,3000,a));
            case "O7-A2": return Spread(Magic,15,4);
            case "O7-A3": return Select(3,x=>x.Has(Poison),x=> { Hit(x,100); Damage(a,x,x.Sum(Poison),1); });
            case "O7-B1": return Piercing(5) && Self(Shield,70,4);
            case "O7-B2": return a.Health<=.65 && Aura(2,2,Pierce,-30,4);
            default: throw new InvalidOperationException(skill.Id);
        }

        static double RangedDistanceSquared(double original格数)
            => Math.Pow(original格数*BalanceScale.RangedReach,2);
    }
}
}
