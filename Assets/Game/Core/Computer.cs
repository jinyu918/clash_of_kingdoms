#nullable enable
using System;
using System.Linq;

namespace ClashOfKingdoms
{
public sealed partial class GameController
{
    private int _threatRow;

    public bool ComputerAct(Difficulty difficulty, out string error)
    {
        if (!CanAcceptBuild(out error)) return false;
        var state = GetSide(Side.Computer);
        if (difficulty == Difficulty.Hard && TryHardTactic(state))
        {
            error = string.Empty;
            return true;
        }
        var board = state.Statues;
        var cells = (from r in Enumerable.Range(1, RuleConfig.GridRows)
                     from c in Enumerable.Range(1, RuleConfig.GridColumns)
                     let cell = new Cell(r,c) where !board.ContainsKey(cell) select cell).ToArray();
        var choices = state.Deck.Select(id=>_rules.Units[id]).Where(x=>x.Cost<=state.Gold).ToArray();
        var upgrades = (from s in board.Values from route in _rules.Evolutions[s.UnitId]
                        where (s.EvolutionRouteId==null || s.EvolutionRouteId==route.Id)
                        && s.EvolutionTier<route.Tiers.Count && route.Tiers[s.EvolutionTier].Price<=state.Gold
                        select (s,route)).ToArray();
        var upgradeChance = difficulty switch
        {
            Difficulty.Easy => 0,
            Difficulty.Normal => 2,
            _ => 1
        };
        var preferredUpgrade = upgrades
            .OrderByDescending(UpgradeScore)
            .ThenBy(x => x.s.Id)
            .FirstOrDefault();
        var canUpgrade = preferredUpgrade.s != null &&
            state.Gold >= preferredUpgrade.route.Tiers[preferredUpgrade.s.EvolutionTier].Price;
        var shouldUpgrade = difficulty == Difficulty.Hard
            ? board.Count >= 12 && canUpgrade
            : board.Count >= 2 && _random.Next(upgradeChance + 1) == 0;
        if (upgrades.Length>0 && (choices.Length==0 || cells.Length==0 || shouldUpgrade))
        {
            var s = preferredUpgrade.s!;
            var path = preferredUpgrade.route!;
            return Evolve(Side.Computer,s.Id,path.Id,s.EvolutionTier+1,out error);
        }
        if (choices.Length==0 || cells.Length==0) { error="没有可执行操作"; return false; }
        if (difficulty==Difficulty.Easy)
            return Build(Side.Computer,choices[_random.Next(choices.Length)].Id,cells[_random.Next(cells.Length)],out error);

        var enemies = GetSide(Side.Player).Soldiers.Values;
        var hasFrontline = board.Values.Any(x =>
        {
            var unit = _rules.Units[x.UnitId];
            return unit.MaxHp >= 400 || unit.Armor >= 40;
        });
        var hasBackline = board.Values.Any(x => _rules.Units[x.UnitId].Range == RangeClass.Ranged);
        var enemyArmor = enemies.Select(x => x.Definition.ArmorType).ToArray();
        int melee = board.Values.Count(x=>_rules.Units[x.UnitId].Range==RangeClass.Melee);
        var desired = melee*2>board.Count ? RangeClass.Ranged : RangeClass.Melee;
        double best = double.MinValue;
        Cell slot = default;
        var pick = choices[0];
        foreach (var unit in choices)
        {
            double score = unit.Range==desired ? 3 : 0;
            if (difficulty==Difficulty.Hard)
            {
                score += 8 * (unit.Attack + unit.MaxHp / 20d) / Math.Max(1, unit.Cost);
                if (enemies.Count>0)
                    score += 24*enemies.Average(x=>_rules.Counters[unit.AttackType][x.Definition.ArmorType]);
                if (!hasFrontline) score += unit.MaxHp >= 400 || unit.Armor >= 40 ? 28 : -8;
                if (!hasBackline && unit.Range == RangeClass.Ranged) score += 16;
                if (board.Count < 6 && unit.MaxHp < 250) score -= 8;
                if (enemyArmor.Contains(ArmorType.Heavy) && unit.AttackType == AttackType.Magic) score += 10;
                if (enemyArmor.Contains(ArmorType.Light) && unit.AttackType == AttackType.Pierce) score += 8;
            }
            foreach (var cell in cells)
            {
                bool Same(int r,int c,RangeClass type) => board.TryGetValue(new Cell(r,c),out var s) &&
                    _rules.Units[s.UnitId].Range==type;
                int row=cell.Row, col=cell.Col;
                bool Adjacent(int d) => Same(row+d,col,unit.Range);
                bool line = Adjacent(-1) && (Adjacent(-2)||Adjacent(1)) || Adjacent(1) && Adjacent(2);
                bool cover = unit.Range==RangeClass.Melee ? Same(row,col-1,RangeClass.Ranged) : Same(row,col+1,RangeClass.Melee);
                double value = score + (line ? 10 : 0) + (cover ? 8 : 0) + (Adjacent(-1)||Adjacent(1) ? 2 : 0)
                    + (difficulty==Difficulty.Hard && row==_threatRow ? 8 : 0) + _random.NextDouble() * (difficulty==Difficulty.Hard ? .25 : 1);
                if (value<=best) continue;
                best=value;
                slot=cell;
                pick=unit;
            }
        }
        return Build(Side.Computer,pick.Id,slot,out error);

        double UpgradeScore((StatueState s, EvolutionRoute route) item)
        {
            var tier = item.route.Tiers[item.s.EvolutionTier];
            var unit = _rules.Units[item.s.UnitId];
            var stat = tier.Stat switch
            {
                Growth.Health => 5d,
                Growth.Attack => 5d,
                Growth.Rate => 4.5d,
                Growth.Passive => 4.5d,
                Growth.Armor => 4d,
                Growth.Reach => 3d,
                Growth.Speed => 3d,
                _ => 0d
            };
            var routeLength = item.route.Tiers.Count == 3 ? 1.5 : 0;
            var frontline = unit.Range == RangeClass.Melee && (unit.MaxHp >= 400 || unit.Armor >= 40) ? 1.5 : 0;
            var firstTier = item.s.EvolutionTier == 0 ? 2 : 0;
            return firstTier + stat + routeLength + frontline - tier.Price / 500d;
        }
    }

    private bool TryHardTactic(SideState state)
    {
        if (Phase != Phase.Battle) return false;
        var allies = state.Soldiers.Values.Where(x => x.Alive).ToArray();
        var enemies = GetSide(Side.Player).Soldiers.Values.Where(x => x.Alive).ToArray();
        if (allies.Length == 0 || enemies.Length == 0) return false;

        var weakestEnemy = enemies.OrderBy(x => x.Health).ThenBy(x => x.Id).First();
        var enemyCluster = enemies.OrderBy(x => x.Position.DistanceSquared(weakestEnemy.Position)).Take(4).ToArray();
        var weakestAlly = allies.OrderBy(x => x.Health).ThenBy(x => x.Id).First();
        var allyCluster = allies.OrderBy(x => x.Position.DistanceSquared(weakestAlly.Position)).Take(4).ToArray();

        if (weakestEnemy.Health <= .35 && TryCast(SpellKind.Lightning, weakestEnemy.Position, state.Gold >= _rules.Spells[SpellKind.Lightning].Price + 90))
            return true;
        if (enemyCluster.Length >= 3 && TryCast(SpellKind.Frost, weakestEnemy.Position, state.Gold >= _rules.Spells[SpellKind.Frost].Price + 90))
            return true;
        if (weakestAlly.Health <= .45 && TryCast(SpellKind.Barrier, weakestAlly.Position, state.Gold >= _rules.Spells[SpellKind.Barrier].Price + 90))
            return true;
        if (weakestAlly.Health <= .65 && TryCast(SpellKind.Heal, weakestAlly.Position, state.Gold >= _rules.Spells[SpellKind.Heal].Price + 90))
            return true;
        if (allyCluster.Length >= 3 && enemyCluster.Length >= 2 && TryCast(SpellKind.Anthem, weakestAlly.Position, state.Gold >= _rules.Spells[SpellKind.Anthem].Price + 90))
            return true;

        if (GetStrategyCooldownRemaining(Side.Computer) == 0)
        {
            var enemiesAtHome = enemies.Count(x => BattlefieldLayout.IsHome(Side.Computer, x.Position.X));
            var alliesAtHome = allies.Count(x => BattlefieldLayout.IsHome(Side.Computer, x.Position.X));
            if (enemiesAtHome >= 2 && UseStrategy(Side.Computer, StrategyKind.Hold, out _)) return true;
            if (alliesAtHome >= 2 && UseStrategy(Side.Computer, StrategyKind.Charge, out _)) return true;
        }
        return false;

        bool TryCast(SpellKind kind, Vec2 point, bool affordable)
        {
            if (!affordable) return false;
            if (!Owns(Side.Computer, kind) && !BuySpell(Side.Computer, kind, out _)) return false;
            return Remaining(Side.Computer, kind) == 0 && CastSpell(Side.Computer, kind, point, out _);
        }
    }
}
}
