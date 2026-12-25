#nullable enable
using System;
using System.Linq;

namespace ClashOfKingdoms
{
public sealed partial class GameController
{
    public bool Owns(Side side, SpellKind kind) => _sides[side].SpellReady.ContainsKey(kind);
    public long Remaining(Side side, SpellKind kind) =>
        _sides[side].SpellReady.TryGetValue(kind,out var end) ? Math.Max(0,end-_nowMs) : 0;

    public bool BuySpell(Side side, SpellKind kind, out string error)
    {
        if (Phase is not (Phase.Preparation or Phase.Battle) || !_rules.Spells.TryGetValue(kind,out var spell))
        { error="无法购买法术"; return false; }
        if (Owns(side,kind)) { error="本局已购买"; return false; }
        var state = _sides[side];
        if (!TrySpend(state,LedgerKind.Spell,spell.Price,out error)) return false;
        state.SpellReady.Add(kind,0);
        StateChanged?.Invoke();
        return true;
    }

    public bool CastSpell(Side side, SpellKind kind, Vec2 point, out string error)
    {
        if (!Owns(side,kind)) { error="请先购买法术"; return false; }
        if (Phase != Phase.Battle) { error="须在交战期间施放"; return false; }
        if (Remaining(side,kind)>0) { error="法术冷却中"; return false; }
        if (!(point.X>=0 && point.X<=24 && point.Y>=0 && point.Y<=6))
        { error="目标超出战场"; return false; }
        var spell = _rules.Spells[kind];
        var targets = _sides[spell.Friendly ? side : Battlefield.Enemy(side)].Soldiers.Values
            .Where(x=>x.Alive && x.Position.DistanceSquared(point)<=spell.Radius*spell.Radius &&
                (kind!=SpellKind.Heal || x.Hp<x.MaxHp)).ToArray();
        if (targets.Length==0) { error="范围内没有有效目标"; return false; }
        foreach (var target in targets)
        {
            switch (kind)
            {
                case SpellKind.Lightning:
                    _field.Damage(null,target,spell.Power,1,0,side);
                    if (!target.Alive) _sides[target.Side].Soldiers.Remove(target.Id);
                    break;
                case SpellKind.Heal: _field.Restore(target,spell.Power); break;
                case SpellKind.Frost: Apply(target,Modifier.Slow); break;
                case SpellKind.Barrier: Apply(target,Modifier.Shield); break;
                case SpellKind.Anthem: Apply(target,Modifier.Attack); break;
            }
        }
        _field.FlushHealing();
        _sides[side].SpellReady[kind] = _nowMs+spell.CooldownMs;
        StateChanged?.Invoke();
        error = string.Empty;
        return true;

        void Apply(SoldierState target,Modifier modifier) =>
            target.Grant(spell.Name,modifier,spell.Power,_nowMs,spell.DurationMs);
    }
}
}
