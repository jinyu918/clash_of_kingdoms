#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;

namespace ClashOfKingdoms
{
public sealed record Shot(SoldierState Source, SoldierState Target, Vec2 Start, long Fired, long Arrival, double Power, double Cover);
public sealed record FireZone(SoldierState Source, Vec2 Center, double Power, long Next, long End);

internal sealed partial class Battlefield
{
    private readonly RuleConfig rules;
    private readonly IReadOnlyDictionary<Side, SideState> sides;
    private readonly Action<Side,SoldierState> kill;
    private readonly Action<Side,SoldierState> breach;
    private readonly List<SoldierState> actors = new();
    private readonly List<Shot> shots = new();
    private readonly List<FireZone> fires = new();
    private readonly List<(SoldierState target, double amount)> healing = new();
    private long now;
    public IReadOnlyList<Shot> Shots => shots;
    public IReadOnlyList<FireZone> Fires => fires;

    public Battlefield(RuleConfig config, IReadOnlyDictionary<Side, SideState> armies,
        Action<Side,SoldierState> onKill, Action<Side,SoldierState> onBreach)
    {
        rules = config;
        sides = armies;
        kill = onKill;
        breach = onBreach;
    }

    internal static Side Enemy(Side side) => side == Side.Player ? Side.Computer : Side.Player;
    private Dictionary<long,SoldierState> Army(Side side) => sides[side].Soldiers;
    private static double Distance(SoldierState a, SoldierState b) => a.Position.DistanceSquared(b.Position);
    private static int Round(double value) => (int)Math.Floor(value + .5);
    private static bool InRange(SoldierState a, SoldierState b) => Distance(a,b) <= a.Definition.Reach * a.Definition.Reach;
    private SoldierState? FindTarget(SoldierState a)
    {
        var enemies = Army(Enemy(a.Side));
        if (enemies.TryGetValue(a.LockedId, out var current) && current.Alive && InRange(a,current)) return current;
        SoldierState? nearest = null;
        var best = double.MaxValue;
        foreach (var b in enemies.Values)
        {
            if (!b.Alive) continue;
            double d = Distance(a,b);
            if (d < best || (d == best && b.Id < nearest!.Id)) { best = d; nearest = b; }
        }
        a.LockedId = nearest != null && InRange(a, nearest) ? nearest.Id : 0;
        return nearest;
    }

    public void Step(long time, long elapsed)
    {
        now = time;
        actors.Clear();
        foreach (var army in sides.Values) actors.AddRange(army.Soldiers.Values);
        foreach (var a in actors) Tick(a);
        for (int i = 0; i < fires.Count; i++)
        {
            var f = fires[i];
            if (now < f.Next) continue;
            foreach (var b in Nearby(Enemy(f.Source.Side), f.Center, 1.5, 4))
                Damage(f.Source, b, f.Power, .4);
            if (f.Next >= f.End) fires.RemoveAt(i--);
            else fires[i] = f with { Next = f.Next + 1000 };
        }
        for (int i = 0; i < shots.Count; i++)
        {
            var s = shots[i];
            if (s.Target.Alive && now < s.Arrival) continue;
            shots.RemoveAt(i--);
            if (s.Target.Alive) BasicHit(s.Source, s.Target, s.Power, s.Cover);
        }
        foreach (var a in actors)
        {
            if (!a.Alive) continue;
            var closest = FindTarget(a);
            var target = a.LockedId == 0 ? null : closest;
            if (a.Tier > 0 && now >= a.NextCast) AutoCast(a, target, closest);
            if (target != null && target.Alive)
            {
                if (now < a.NextAttackMs) continue;
                var bonus = a.FirstHitPending ? rules.Cover : 1;
                a.FirstHitPending = false;
                if (a.Definition.Range == RangeClass.Melee) BasicHit(a, target, a.CurrentAttack, bonus);
                else shots.Add(new Shot(a, target, a.Position, now, now + (long)Math.Ceiling(Math.Sqrt(Distance(a,target))*100),
                    a.CurrentAttack, bonus));
                a.NextAttackMs = now + (long)Math.Ceiling(1000 / a.Rate);
            }
            else
            {
                var sign = a.Side == Side.Player ? 1 : -1;
                a.Position = new Vec2(a.Position.X + sign * a.MoveRate(now - elapsed) * elapsed / 1000, a.Position.Y);
            }
        }
        FlushHealing();
        foreach (var a in actors)
        {
            if (!a.Alive) Army(a.Side).Remove(a.Id);
            else if (a.Side == Side.Player ? a.Position.X >= 21 - 1e-9 : a.Position.X <= 3 + 1e-9)
            {
                breach(a.Side,a);
                a.Hp = 0;
            }
        }
    }

    private void Tick(SoldierState a)
    {
        for (int i = a.Effects.Count-1; i >= 0; i--)
        {
            var e = a.Effects[i];
            if (now >= e.Next && e.Next <= e.End)
            {
                if (e.Kind == Modifier.Poison) Damage(e.Source!, a, e.Power, 1);
                if (e.Kind == Modifier.Regen) Restore(a, e.Power);
                e.Next += 1000;
            }
            if (now >= e.End) a.Effects.RemoveAt(i);
        }
    }

    internal void Restore(SoldierState unit, double amount) => healing.Add((unit, amount));
    internal void FlushHealing()
    {
        foreach (var (target,amount) in healing)
            if (target.Alive) target.Hp = Math.Min(target.MaxHp, target.Hp + Round(amount * target.Factor(Modifier.Heal)));
        healing.Clear();
    }
    internal int Damage(SoldierState? a, SoldierState b, double power, double coefficient, int pierce = 0,
        Side caster = Side.Player)
    {
        if (!b.Alive) return 0;
        var type = a?.Definition.AttackType ?? AttackType.Magic;
        if (a?.Definition.Id == "H6") pierce += a.PassiveOr(15);
        var scale = coefficient * b.Factor(Modifier.Taken);
        if (type == AttackType.Pierce)
        {
            scale *= b.Factor(Modifier.Pierce);
            if (b.Definition.Id == "H2") scale *= 1 - b.PassiveOr(20)/100d;
        }
        if (type == AttackType.Magic) scale *= b.Factor(Modifier.Magic);
        var damage = Combat.ResolveHit(power,type,b.Definition.ArmorType,b.CurrentArmor-pierce,rules,scale).Damage;
        int lost = Math.Min(b.Hp, b.Absorb(damage));
        b.Hp -= lost;
        b.LastDamage = damage;
        b.LastHitMs = now;
        if (!b.Alive)
        {
            kill(a?.Side ?? caster,b);
            if (a?.Definition.Id == "O3") Restore(a,a.PassiveOr(35));
        }
        else if (b.Definition.Id == "E3" && !b.Recovered && b.Health <= .5)
        {
            b.Recovered = true;
            Restore(b,b.MaxHp * b.PassiveOr(12)/100d);
        }
        return lost;
    }

    internal void BasicHit(SoldierState a, SoldierState b, double power, double cover)
    {
        if (!b.Alive) return;
        a.Hits++;
        a.Streak = a.LastVictim == b.Id ? a.Streak + 1 : 1;
        a.LastVictim = b.Id;
        int bonus = a.Definition.Id switch
        {
            "H1" when a.Hits % 3 == 0 => a.PassiveOr(30),
            "H3" when a.Hits == 1 => 50,
            "H4" when a.Streak >= 3 => 20,
            "E1" when b.Health < a.PassiveOr(35)/100d => 30,
            "E2" when Distance(a,b)>1 => 20,
            "E4" when Distance(a,b)>=16 => a.PassiveOr(20),
            "E6" when b.Definition.ArmorType == ArmorType.Heavy => a.PassiveOr(15),
            "O1" when a.Health<=.5 => a.PassiveOr(25),
            "O2" when b.Definition.Range == RangeClass.Ranged => a.PassiveOr(25),
            "O5" when b.Health<=.5 => a.PassiveOr(20),
            _ => 0
        };
        Damage(a,b,power,cover * (1 + bonus/100d));
        switch (a.Definition.Id)
        {
            case "H5": Splash(b.Position,1,2,a.PassiveOr(35)); break;
            case "H7" when a.Hits%3==0: Splash(b.Position,2,2,a.PassiveOr(50)); break;
            case "O4" when a.Hits%3==0: Splash(a.Position,1.8,3,a.PassiveOr(45)); break;
            case "E5" when a.Hits%3==0:
                foreach (var friend in Friends(a,3,1,x=>x.Hp<x.MaxHp)) Restore(friend,a.PassiveOr(40));
                break;
            case "E7" when a.Hits%2==0: b.Grant("风切",Modifier.Slow,a.PassiveOr(25),now,1500); break;
            case "O6": b.Grant("蚀咒",Modifier.Armor,-a.PassiveOr(10),now,3000); break;
            case "O7": b.Grant("毒牙",Modifier.Poison,a.PassiveOr(8),now,3000,a); break;
        }
        void Splash(Vec2 center,double radius,int count,int percent)
        {
            foreach (var other in Nearby(b.Side,center,radius,count,x=>x!=b)) Damage(a,other,power,percent/100d);
        }
    }

    private IEnumerable<SoldierState> Nearby(Side side, Vec2 center, double radius, int count,
        Func<SoldierState,bool>? filter = null, Func<SoldierState,double>? order = null)
    {
        var candidates = Army(side).Values.Where(x=>x.Alive && center.DistanceSquared(x.Position)<=radius*radius &&
            (filter == null || filter(x)));
        return candidates.OrderBy(order ?? (x=>center.DistanceSquared(x.Position))).ThenBy(x=>x.Id).Take(count);
    }
    private IEnumerable<SoldierState> Friends(SoldierState a,double radius,int count,Func<SoldierState,bool>? filter = null)
        => Nearby(a.Side,a.Position,radius,count,x=>x!=a && (filter==null || filter(x)),x=>x.Health);
}
}
