#nullable enable
using System;
using System.Linq;

namespace ClashOfKingdoms
{
internal sealed partial class Battlefield
{
    private Status? Seeds(SoldierState fairy,SoldierState enemy)
    {
        foreach (var effect in enemy.Effects)
            if (effect.Name=="花种" && effect.Source==fairy && effect.End>now) return effect;
        return null;
    }

    private void Seed(SoldierState fairy,SoldierState enemy,double power,bool spread)
    {
        var seeds=Seeds(fairy,enemy);
        if (seeds==null)
        {
            seeds=new Status("花种",Modifier.Mark,now) { Source=fairy };
            enemy.Effects.Add(seeds);
        }
        seeds.End=now+4000;
        seeds.Power=Math.Min(seeds.Power+1,spread?2:3);
        if (seeds.Power<3) return;
        enemy.Effects.Remove(seeds);
        Bloom(fairy,enemy,power,0);
    }

    private void Bloom(SoldierState fairy,SoldierState enemy,double power,int detonated)
    {
        bool explosive=fairy.Learned("E4-B"), dew=fairy.Learned("E4-A");
        Trigger(PassiveEvent.Bloom,fairy,enemy);
        Damage(fairy,enemy,power,explosive?1.2+.3*detonated:.7);
        if (explosive)
            foreach (var other in Nearby(enemy.Side,enemy.Position,1,2,x=>x!=enemy).ToArray())
            {
                Damage(fairy,other,power,.6);
                if (other.Alive && detonated==0)
                {
                    Trigger(PassiveEvent.Sow,enemy,other);
                    Seed(fairy,other,power,true);
                }
            }
        foreach (var ally in Nearby(fairy.Side,enemy.Position,4d/3,dew?2:1,x=>x.Hp<x.MaxHp,x=>x.Health))
        {
            Trigger(dew?PassiveEvent.Dew:PassiveEvent.Petal,enemy,ally);
            Restore(ally,power*(dew ? .8 : .6),fairy);
            if (dew && ally.Health<.4) ally.Grant("E4-A1",Modifier.Shield,15,now,3000,fairy);
        }
        if (!fairy.Learned("E4-A",2)) return;
        foreach (var zone in zones)
            if (zone.Id=="E4-A2" && zone.Source==fairy && zone.ExtraHeals<3)
            {
                HealGarden(zone,5,int.MaxValue);
                zone.ExtraHeals++;
            }
    }

    private void HealGarden(SkillZone zone,int amount,int limit)
    {
        foreach (var ally in Nearby(zone.Source.Side,zone.Center,zone.Radius,limit,
                     x=>x!=zone.Source && x.Hp<x.MaxHp,x=>x.Health))
            Restore(ally,amount,zone.Source);
    }

    private bool FlowerVolley(SoldierState fairy,SoldierState? primary,double power)
    {
        bool Seeded(SoldierState enemy) => Seeds(fairy,enemy)!=null;
        var side=Enemy(fairy.Side);
        double range=fairy.Definition.Reach;
        if (primary==null || Seeds(fairy,primary)?.Power!=2)
        {
            int count=0;
            foreach (var enemy in Army(side).Values)
            {
                if (!enemy.Alive || !fairy.Position.Within(enemy.Position,range) || !Seeded(enemy)) continue;
                if (++count==2) break;
            }
            if (count<2) return false;
        }
        var targets=Nearby(side,fairy.Position,range,4,Seeded)
            .Concat(Nearby(side,fairy.Position,range,4,x=>!Seeded(x))).Take(4);
        foreach (var enemy in targets)
        {
            long travel=(long)Math.Ceiling(Math.Sqrt(Distance(fairy,enemy))*100);
            var shot=new Shot(fairy,enemy,fairy.Position,now,now+Math.Max(1,travel),power,1,true);
            shots.Add(shot);
            ShotFired?.Invoke(shot);
        }
        return true;
    }

    private void FlowerImpact(Shot shot)
    {
        var seeds=Seeds(shot.Source,shot.Target);
        Damage(shot.Source,shot.Target,shot.Power,1);
        if (seeds==null) return;
        shot.Target.Effects.Remove(seeds);
        Bloom(shot.Source,shot.Target,shot.Power,seeds.Power);
    }
}
}
