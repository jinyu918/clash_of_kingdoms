#nullable enable
using System;
using System.Collections.Generic;

namespace ClashOfKingdoms
{
internal enum Modifier { Armor, Attack, Rate, Move, Slow, Root, Stun, Taken, Pierce, Magic, Heal, Shield, Poison, Regen, Bleed, Outgoing, Mark }
internal sealed class Status
{
    public readonly string Name;
    public readonly Modifier Kind;
    public int Power;
    public long End, Next;
    public SoldierState? Source;

    public Status(string name, Modifier kind, long now)
    {
        Name = name;
        Kind = kind;
        Next = now + 1000;
    }
}

public sealed partial class SoldierState
{
    internal readonly List<Status> Effects = new();
    internal SoldierState? King;
    internal long Expires, ThunderEnd, RapidEnd;
    internal Vec2 ThunderCenter;
    internal int ThunderHits, SlashHits, Slashes, ArrowHits;
    internal bool Charged, PawUsed, SprintAttack, Pounced;
    internal Vec2? ShieldWall;
    internal bool Learned(string route,int tier=1) => Route?.Id==route && Tier>=tier;
    internal Status? Effect(string name,Modifier kind=Modifier.Mark)
    {
        foreach (var e in Effects)
            if (e.Name==name && e.Kind==kind && e.Power!=0) return e;
        return null;
    }
    internal bool Active(string name,Modifier kind=Modifier.Mark) => Effect(name,kind)!=null;
    internal int Hits, Streak;
    internal long LastVictim, LockedId, NextCast;
    internal long LastAttackMs = -5000, TransformedAt;
    internal Vec2 AttackTarget, PreviousPosition;
    internal double WalkPixels;
    internal bool Moving;
    internal Vec2 Destination;
    internal readonly long[] Ready = new long[3];
    public string LastSkill { get; internal set; } = "";
    public long LastCastMs { get; internal set; } = -5000;
    public long LastHitMs { get; internal set; } = -5000;
    public int LastDamage { get; internal set; }
    public int CurrentArmor => Math.Max(0, RuntimeArmor + Sum(Modifier.Armor));
    public int TotalShield => Shield + Sum(Modifier.Shield);
    public double CurrentAttack => Attack * Factor(Modifier.Attack);
    public double Rate => RuntimeRate * Factor(Modifier.Rate) / AttackIntervalMultiplier;
    public double Health => (double)Hp / MaxHp;
    public double MoveRate(long now)
    {
        if (HoldUntilMs > now || Has(Modifier.Root) || Has(Modifier.Stun)) return 0;
        int slow = 0;
        foreach (var e in Effects) if (e.Kind == Modifier.Slow) slow = Math.Max(slow, e.Power);
        return Definition.Speed * (ChargeUntilMs > now ? 2 : 1) * Factor(Modifier.Move) * (1 - slow / 100d);
    }
    internal int Sum(Modifier kind)
    {
        int total = 0;
        foreach (var e in Effects) if (e.Kind == kind) total += e.Power;
        return total;
    }
    internal bool Has(Modifier kind)
    {
        foreach (var e in Effects) if (e.Kind == kind) return true;
        return false;
    }
    internal double Factor(Modifier kind)
    {
        double factor = 1;
        foreach (var e in Effects) if (e.Kind == kind) factor *= 1 + e.Power / 100d;
        if (Definition.Id=="O1" && Health<=.5)
        {
            if (kind==Modifier.Attack) factor*=1+BloodRageAttackPercent/100d;
            if (kind==Modifier.Rate) factor*=1+BloodRageRatePercent/100d;
        }
        return factor;
    }
    internal void Grant(string name, Modifier kind, int power, long now, int duration, SoldierState? source = null)
    {
        if (!Alive) return;
        if (source != null && source.Side == Side && kind is Modifier.Armor or Modifier.Attack or Modifier.Rate or Modifier.Move or Modifier.Taken or Modifier.Pierce or Modifier.Magic or Modifier.Heal or Modifier.Shield)
        {
            source.BuffApplications++;
            source.BuffScore += Math.Abs(power);
        }
        Status? effect = null;
        foreach (var e in Effects)
            if (e.Kind == kind && e.Name == name) { effect = e; break; }
        if (effect == null)
        {
            effect = new Status(name, kind, now);
            Effects.Add(effect);
        }
        if (Math.Abs(power) >= Math.Abs(effect.Power))
        {
            effect.Power = power;
            effect.Source = source;
        }
        effect.End = now + duration;
    }
    internal int Absorb(int damage)
    {
        foreach (var e in Effects)
        {
            if (e.Kind != Modifier.Shield) continue;
            var used = Math.Min(damage, e.Power);
            e.Power -= used;
            damage -= used;
        }
        int wall = Math.Min(Shield, damage);
        Shield -= wall;
        return damage - wall;
    }

    internal int StripShield(int amount)
    {
        var removed = 0;
        foreach (var e in Effects)
        {
            if (e.Kind != Modifier.Shield || amount <= 0) continue;
            var take = Math.Min(amount, e.Power);
            e.Power -= take;
            amount -= take;
            removed += take;
        }
        var fromBase = Math.Min(amount, Shield);
        Shield -= fromBase;
        return removed + fromBase;
    }
}
}
