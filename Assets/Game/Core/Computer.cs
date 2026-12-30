#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;

namespace ClashOfKingdoms
{
public sealed partial class GameController
{
    private enum Approach { Elite, Formation, Balanced }
    private Approach _approach = Approach.Balanced;
    private readonly Queue<string> _opening = new();
    private readonly Queue<int> _waveStarts = new();
    private readonly Queue<(int wave, int row)> _breaches = new();

    private void RecordWaveStart()
    {
        _waveStarts.Enqueue(_combatants.Count);
        if (_waveStarts.Count > 3) _waveStarts.Dequeue();
        while (_breaches.Count > 0 && _breaches.Peek().wave <= Wave - 3) _breaches.Dequeue();
    }

    private void RecordBreach(SoldierState soldier) =>
        _breaches.Enqueue((Wave, RuleConfig.GridRows + 1 - (int)Math.Ceiling(soldier.Position.Y)));

    public bool ComputerAct(Difficulty difficulty, out string error)
    {
        if (!CanAcceptBuild(out error)) return false;
        var state = GetSide(Side.Computer);
        var hard = difficulty == Difficulty.Hard;
        var easy = difficulty == Difficulty.Easy;
        if (!easy && Phase == Phase.Battle && TryTactic(state, hard)) return true;
        var board = state.Statues;
        var deck = state.Deck.Select(id => _rules.Units[id]).ToArray();
        var full = board.Count == RuleConfig.GridCapacity;
        var affordable = deck.Where(x => x.Cost <= state.Gold).ToArray();
        if (Wave == 0 && !easy && !full)
        {
            if (board.Count == 0 && state.Gold >= _rules.BaseGold * 7)
            {
                _approach = hard ? (Approach)_random.Next(3) :
                    (_random.Next(4) == 0 ? Approach.Elite : Approach.Formation);
                if (hard && deck[1].Id == "E5" && deck[0].Id is ("E3" or "O2" or "H3") &&
                    deck[0].Cost + deck[1].Cost <= state.Gold)
                {
                    _approach = Approach.Elite;
                    _opening.Enqueue(deck[0].Id);
                    _opening.Enqueue(deck[1].Id);
                }
                else PlanOpening(deck, state.Gold, hard);
            }
            if (_opening.Count > 0)
                return Deploy(_rules.Units[_opening.Dequeue()], difficulty, 0, out error);
        }

        bool canUpgrade = easy ? Wave >= 3 && board.Count >= 4 : board.Count >= 2;
        if (!full && !canUpgrade && affordable.Length == 0) { error = "没有可执行操作"; return false; }
        var army = board.Values.Select(s => _rules.Units[s.UnitId]).ToArray();
        int melee = army.Count(x => x.Range == RangeClass.Melee);
        var desired = melee * 2 > army.Length ? RangeClass.Ranged : RangeClass.Melee;
        var recent = _combatants.Skip(hard && _waveStarts.Count > 0 ? _waveStarts.Peek() :
            _waveStarts.LastOrDefault()).ToArray();
        var enemies = recent.Where(x => x.Side == Side.Player).Select(x => x.Definition).ToArray();
        int threatened = hard ? _breaches.GroupBy(x => x.row).OrderByDescending(g => g.Count())
            .ThenByDescending(g => g.Last().wave).Select(g => g.Key).FirstOrDefault() : 0;
        bool rush = enemies.Count(x => x.Range == RangeClass.Melee) * 2 > enemies.Length;
        bool air = enemies.Any(x => x.Flying);
        bool needHunter = hard && air && army.All(x => x.Id != "O4") && deck.Any(x => x.Id == "O4");
        int income = Economy.RoundReward(_rules.BaseGold, Math.Max(1, Wave));
        int budget = hard && !full && Wave > 0 && Wave < RuleConfig.MaxRounds - 1
            ? state.Gold + income * 2 : state.Gold;
        int tiers = board.Values.Sum(s => s.EvolutionTier);
        bool enemyInvested = hard && recent.Any(x => x.Side == Side.Player && x.Tier > 0);
        bool armoredCore = hard && recent.Any(x => x.Side == Side.Player && x.Tier > 0 && x.Definition.ArmorType == ArmorType.Heavy);
        bool needMagic = armoredCore && army.All(x => x.AttackType != AttackType.Magic) && deck.Any(x => x.AttackType == AttackType.Magic);
        int opposingCount = _waveStarts.Count == 0 ? 0 : _combatants.Skip(_waveStarts.Last()).Count(x => x.Side == Side.Player);
        bool expand = hard && tiers >= 4 && (opposingCount >= board.Count + 2 ||
            board.Count < 8 && state.Hp > GetSide(Side.Player).Hp + 15);
        bool needAnchor = armoredCore && army.All(x => x.MaxHp < 400) && deck.Any(x => x.MaxHp >= 400);
        bool invest = _approach switch
        {
            Approach.Elite => tiers < board.Count + 1,
            Approach.Formation => board.Count >= 6 && tiers * 2 < board.Count,
            _ => tiers < board.Count - 2
        };
        bool exposed = threatened > 0 && !board.Keys.Any(cell => cell.Row == threatened);
        bool reinforce = needHunter || needAnchor || (needMagic && tiers >= 2) || exposed || expand;
        bool upgrade = full || canUpgrade && !reinforce &&
            (easy ? Wave % 5 == 0 && _random.Next(5) == 0 :
                invest || enemyInvested && tiers < board.Count + 1);
        if (upgrade)
        {
            var options = from s in board.Values
                          from route in _rules.Evolutions[s.UnitId]
                          where (s.EvolutionRouteId == null || s.EvolutionRouteId == route.Id)
                              && s.EvolutionTier < route.Tiers.Count
                          let price = route.Tiers[s.EvolutionTier].Price
                          where price <= budget
                          orderby easy ? _random.NextDouble() : UpgradeScore(s, route, price) descending
                          select (s, route, price);
            var choice = options.FirstOrDefault();
            if (choice.s != null)
            {
                if (choice.price > state.Gold)
                { error = "预留进化金币"; return false; }
                return Evolve(Side.Computer, choice.s.Id, choice.route.Id, choice.s.EvolutionTier + 1, out error);
            }
        }
        if (full || affordable.Length == 0) { error = "没有可执行操作"; return false; }
        if (easy)
        {
            var cheap = affordable.Where(x => x.Cost <= 270).ToArray();
            var pool = cheap.Length > 0 && _random.Next(4) != 0 ? cheap : affordable;
            return Deploy(pool[_random.Next(pool.Length)], difficulty, 0, out error);
        }
        bool canSave = hard && !exposed && !expand && (board.Count >= 6 || needMagic || needHunter || needAnchor);
        var candidates = canSave ? deck.Where(x => x.Cost <= budget) : affordable;
        var pick = candidates.OrderByDescending(UnitScore).First();
        if (pick.Cost > state.Gold) { error = "预留建造金币"; return false; }
        bool spread = hard && board.Count >= 6 && enemies.Count(x => x.Id is "H5" or "H7" or "E7") * 3 > enemies.Length;

        return Deploy(pick, difficulty, threatened, out error, spread);

        double UnitScore(UnitDefinition unit)
        {
            double score = unit.Range == desired ? 14 : 0;
            if (enemies.Length > 0)
                score += 25 * (enemies.Average(x => _rules.Counters[unit.AttackType][x.ArmorType]) - 1);
            int copies = army.Count(x => x.Id == unit.Id);
            if (!hard) return score + (state.Deck.Take(4).Contains(unit.Id) ? 4 : 0)
                + (unit.Id is "H4" or "E4" or "H1" ? 4 : 0)
                + unit.Attack * unit.AttacksPerSecond * 45 / unit.Cost - copies * 2 + _random.NextDouble() * 6;
            if (needAnchor && unit.MaxHp >= 400) score += 80;
            if (expand && unit.Cost <= 160) score += 10;
            if (unit.AttackType == AttackType.Magic && armoredCore) score += needMagic ? 60 : 12;
            if (army.Length < 6 && unit.Range == desired) score += 20;
            if (state.Deck.Take(2).Contains(unit.Id)) score += 9;
            if (unit.Id is "H4" or "H1") score += 5;
            if (unit.Id is "H6" or "O5" && enemies.Any(x => x.Id is "E4" or "E5")) score += 7;
            if (unit.Id == "E2") score += 10;
            if (unit.Id == "H2" && copies == 0) score += 20;
            if (armoredCore && unit.Id is ("O2" or "E3" or "H2") && copies == 0) score += 12;
            if (unit.Id == "H5" && armoredCore) score += 12;
            if (melee == 0 && unit.Range == RangeClass.Melee && unit.MaxHp >= 400) score += 24;
            if (melee == army.Length && melee > 0 && unit.Range == RangeClass.Ranged) score += 24;
            if (unit.Id == "O4" && air) score += needHunter ? 40 : 9;
            if (unit.Id == "O3" && enemies.Any(x => x.MaxHp >= 400) && copies == 0) score += 9;
            if (unit.Id is "H5" or "E7" or "H7" && enemies.Length >= 6 * Math.Max(1, _waveStarts.Count)) score += 8;
            if (unit.Id is "E2" or "O2" or "E3" && rush) score += 8;
            if (unit.Id == "H3" && !rush) score += 7;
            if (unit.Id is "E5" or "O6" or "H2") score += copies * 5 < army.Length ? 8 : -20;
            if (threatened > 0 && unit.Range == RangeClass.Melee) score += 6;
            var past = recent.Where(x => x.Side == Side.Computer && x.BaseDefinition.Id == unit.Id && !x.Alive).ToArray();
            if (past.Length >= 3 && past.Average(x => x.DamageDone + x.HealingDone + x.BuffScore + x.DamageTaken / 2) < unit.Cost)
                score -= 8;
            return score + (unit.Attack * unit.AttacksPerSecond + unit.MaxHp / 15d) * 35 / unit.Cost
                - copies * 2 + _random.NextDouble() * 3;
        }

        double UpgradeScore(StatueState s, EvolutionRoute route, int price)
        {
            double score = 10 - price / 50d;
            if (!hard) return score + (state.Deck.Take(4).Contains(s.UnitId) ? 4 : 0)
                + (route.Id is "H4-B" or "H1-B" or "E4-B" or "E2-B" or "O1-A" or "H5-A" ? 6 : 0) + (s.EvolutionTier == 0 ? 5 : 0);
            if (armoredCore && _rules.Units[s.UnitId].AttackType == AttackType.Magic) score += 16;
            if (route.Id == "H2-B") score += 40;
            if (route.Id is "O2-B" or "E3-B") score += 36;
            if (route.Id == "H5-A" && armoredCore) score += 12;
            if (state.Deck.Take(2).Contains(s.UnitId)) score += 7;
            if (s.EvolutionTier > 0) score += 34;
            if (route.Id is "E5-A" or "O5-B" or "E2-A" or "O4-B" or "O6-B") score += 8;
            if (route.Id == "H4-B" && s.EvolutionTier == 0) score += 4;
            if (s.UnitId == "H5" && route.Id == (rush ? "H5-B" : "H5-A")) score += 9;
            if (route.Id == "O4-A" && air) score += 14;
            if (route.Id == "H1-A" && threatened > 0) score += 3;
            if (route.Id is "H1-B" or "H4-B" or "E4-B" or "O1-A") score += 4;
            return score + (s.EvolutionTier == 0 ? 4 : 0) +
                (threatened > 0 && s.Cell.Row == threatened ? 5 : 0);
        }
    }

    private void PlanOpening(UnitDefinition[] deck, int gold, bool hard)
    {
        var selection = new List<UnitDefinition>();
        var opponent = hard ? GetSide(Side.Player).Deck.Select(id => _rules.Units[id]).ToArray() : Array.Empty<UnitDefinition>();
        bool air = opponent.Count(x => x.Flying) >= 2;
        bool heavy = opponent.Count(x => x.ArmorType == ArmorType.Heavy) >= 2;
        double best = double.MinValue;
        Search(0, gold);

        void Search(int start, int left)
        {
            int melee = selection.Count(x => x.Range == RangeClass.Melee);
            if (melee > 0 && melee < selection.Count)
            {
                double score = (gold - left) / 15d + selection.Count * 3 - Math.Abs(2 * melee - selection.Count) * 4
                    + selection.Distinct().Count() * 2 + _random.NextDouble() * (hard ? 3 : 9);
                if (air && selection.Any(x => x.Id == "O4")) score += 30;
                if (hard) score += deck.Take(2).Count(x => selection.Contains(x)) * 14;
                if (hard && selection.Any(x => x.MaxHp >= 400)) score += 23;
                if (hard && selection.Any(x => x.Id is "E5" or "H5") && heavy) score += 7;
                if (_approach == Approach.Elite)
                {
                    if (selection.Count == 2) score += 50;
                    if (selection.Any(x => _rules.Evolutions[x.Id].Any(r => r.Tiers[0].Price <= left))) score += 32;
                }
                else if (_approach == Approach.Balanced && selection.Count == 3) score += 18;
                else if (_approach == Approach.Formation && selection.Count >= 4) score += 9;
                if (selection.Any(x => x.Id == "H2")) score += hard ? 4 : 16;
                if (selection.Any(x => x.Id == "H4")) score += hard ? 3 : 5;
                if (selection.Count(x => x.Id == "H2") > 1) score -= 20;
                if (heavy && selection.Any(x => x.Id == "H5")) score += 5;
                if (!hard) score += selection.Count(x => deck.Take(4).Contains(x)) * 3;
                if (selection.Any(x => x.Id is "E5" or "O6") && selection.All(x => x.Range != RangeClass.Ranged || x.Id is "E5" or "O6")) score -= 12;
                if (score > best)
                {
                    best = score;
                    _opening.Clear();
                    foreach (var unit in selection.OrderBy(x => x.Range)) _opening.Enqueue(unit.Id);
                }
            }
            for (int i = start; i < deck.Length; i++)
            {
                if (deck[i].Cost > left || selection.Count(x => x.Id == deck[i].Id) >= 2) continue;
                selection.Add(deck[i]);
                Search(i, left - deck[i].Cost);
                selection.RemoveAt(selection.Count - 1);
            }
        }
    }

    private bool Deploy(UnitDefinition unit, Difficulty difficulty, int threat, out string error, bool spread = false)
    {
        var board = GetSide(Side.Computer).Statues;
        bool melee = unit.Range == RangeClass.Melee;
        bool easy = difficulty == Difficulty.Easy;
        bool ordered = !easy || _random.Next(10) < 7;
        bool Same(int row, int col, RangeClass range) => board.TryGetValue(new Cell(row, col), out var s)
            && _rules.Units[s.UnitId].Range == range;
        double best = double.MinValue;
        Cell slot = default;
        for (int row = 1; row <= RuleConfig.GridRows; row++)
        for (int col = 1; col <= RuleConfig.GridColumns; col++)
        {
            var cell = new Cell(row, col);
            if (board.ContainsKey(cell)) continue;
            double value = _random.NextDouble();
            if (ordered && (col % 2 == 0) == melee) value += 5;
            if (!easy)
            {
                bool Adjacent(int d) => Same(row + d, col, unit.Range);
                bool line = Adjacent(-1) && (Adjacent(-2) || Adjacent(1)) || Adjacent(1) && Adjacent(2);
                if (spread && !line && (Adjacent(-1) || Adjacent(1))) value -= 6;
                bool cover = melee ? Same(row, col - 1, RangeClass.Ranged) : Same(row, col + 1, RangeClass.Melee);
                value += col * 1.5 - Math.Abs(row - 3.5) + (line ? 15 : 0) + (cover ? 8 : 0)
                    + (Adjacent(-1) || Adjacent(1) ? 3 : 0) + (row == threat ? (board.Count < 6 ? 3 : 21) : 0);
            }
            if (value <= best) continue;
            best = value;
            slot = cell;
        }
        return Build(Side.Computer, unit.Id, slot, out error);
    }

    private bool TryTactic(SideState state, bool hard)
    {
        var allies = state.Soldiers.Values.Where(x => x.Alive).ToArray();
        var enemies = GetSide(Side.Player).Soldiers.Values.Where(x => x.Alive).ToArray();
        if (allies.Length == 0 || enemies.Length == 0) return false;
        bool buildingCore = hard && state.Statues.Count >= 2 && state.Statues.Values.All(s => s.EvolutionTier < 2);
        var weakest = enemies.OrderBy(x => x.Hp + x.Shield).First();
        if (hard && Available(SpellKind.Lightning))
        {
            var target = enemies.Where(x => x.Hp + x.Shield <= 95 || x.Health <= .35)
                .OrderByDescending(x => x.Attack * x.Definition.AttacksPerSecond).FirstOrDefault();
            if (target != null && Cast(SpellKind.Lightning, target.Position)) return true;
        }
        if (Cluster(SpellKind.Lightning, enemies, 2)) return true;
        if (Cluster(SpellKind.Heal, allies.Where(x => x.Health < .75).ToArray(), 2)) return true;
        if (!hard && weakest.Health < .40 && Cast(SpellKind.Lightning, weakest.Position)) return true;
        if (hard && allies.Any(a => enemies.Any(e => a.Position.Within(e.Position, 3))))
        {
            if (Cluster(SpellKind.Barrier, allies.Where(x => x.Health < .9).ToArray(), 3)) return true;
            if (Cluster(SpellKind.Anthem, allies, 4)) return true;
            if (Cluster(SpellKind.Frost, enemies, 4)) return true;
        }
        if (GetStrategyCooldownRemaining(Side.Computer) > 0) return false;
        int home = allies.Count(x => BattlefieldLayout.IsHome(Side.Computer, x.Position.X));
        if (home == 0) return false;
        if (enemies.Count(x => BattlefieldLayout.IsHome(Side.Computer, x.Position.X)) >= 2)
            return UseStrategy(Side.Computer, StrategyKind.Hold, out _);
        return home >= 3 && UseStrategy(Side.Computer, StrategyKind.Charge, out _);

        bool Available(SpellKind kind)
        {
            if (Remaining(Side.Computer, kind) > 0) return false;
            if (Owns(Side.Computer, kind)) return true;
            if (buildingCore || hard && kind != SpellKind.Lightning && state.Statues.Count < 9) return false;
            int reserve = kind != SpellKind.Lightning ? 260 :
                state.Statues.Count < 6 && weakest.Health > .10 ? 130 : 0;
            return state.Gold >= _rules.Spells[kind].Price + reserve;
        }

        bool Cluster(SpellKind kind, SoldierState[] targets, int minimum)
        {
            if (targets.Length < minimum || !Available(kind)) return false;
            double radius = _rules.Spells[kind].Radius;
            var best = targets.Select(x => (x.Position, count: targets.Count(y => x.Position.Within(y.Position, radius))))
                .OrderByDescending(x => x.count).First();
            return best.count >= minimum && Cast(kind, best.Position);
        }

        bool Cast(SpellKind kind, Vec2 point) => Available(kind) && BattlefieldLayout.CanTarget(point)
            && (Owns(Side.Computer, kind) || BuySpell(Side.Computer, kind, out _))
            && CastSpell(Side.Computer, kind, point, out _);
    }
}
}
