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
        var board = state.Statues;
        var cells = (from r in Enumerable.Range(1, RuleConfig.GridRows)
                     from c in Enumerable.Range(1, RuleConfig.GridColumns)
                     let cell = new Cell(r,c) where !board.ContainsKey(cell) select cell).ToArray();
        var choices = state.Deck.Select(id=>_rules.Units[id]).Where(x=>x.Cost<=state.Gold).ToArray();
        var upgrades = (from s in board.Values from route in _rules.Evolutions[s.UnitId]
                        where (s.EvolutionRouteId==null || s.EvolutionRouteId==route.Id)
                        && s.EvolutionTier<route.Tiers.Count && route.Tiers[s.EvolutionTier].Price<=state.Gold
                        select (s,route)).ToArray();
        if (upgrades.Length>0 && (choices.Length==0 || cells.Length==0 || (board.Count>=3 && _random.Next(3)==0)))
        {
            var (s,path) = upgrades[_random.Next(upgrades.Length)];
            return Evolve(Side.Computer,s.Id,path.Id,s.EvolutionTier+1,out error);
        }
        if (choices.Length==0 || cells.Length==0) { error="没有可执行操作"; return false; }
        if (difficulty==Difficulty.Easy)
            return Build(Side.Computer,choices[_random.Next(choices.Length)].Id,cells[_random.Next(cells.Length)],out error);

        var enemies = GetSide(Side.Player).Soldiers.Values;
        int melee = board.Values.Count(x=>_rules.Units[x.UnitId].Range==RangeClass.Melee);
        var desired = melee*2>board.Count ? RangeClass.Ranged : RangeClass.Melee;
        double best = double.MinValue;
        Cell slot = default;
        var pick = choices[0];
        foreach (var unit in choices)
        {
            double score = unit.Range==desired ? 3 : 0;
            if (difficulty==Difficulty.Hard && enemies.Count>0)
                score+=12*enemies.Average(x=>_rules.Counters[unit.AttackType][x.Definition.ArmorType]);
            foreach (var cell in cells)
            {
                bool Same(int r,int c,RangeClass type) => board.TryGetValue(new Cell(r,c),out var s) &&
                    _rules.Units[s.UnitId].Range==type;
                int row=cell.Row, col=cell.Col;
                bool Adjacent(int d) => Same(row+d,col,unit.Range);
                bool line = Adjacent(-1) && (Adjacent(-2)||Adjacent(1)) || Adjacent(1) && Adjacent(2);
                bool cover = unit.Range==RangeClass.Melee ? Same(row,col-1,RangeClass.Ranged) : Same(row,col+1,RangeClass.Melee);
                double value = score + (line ? 10 : 0) + (cover ? 8 : 0) + (Adjacent(-1)||Adjacent(1) ? 2 : 0)
                    + (difficulty==Difficulty.Hard && row==_threatRow ? 5 : 0) + _random.NextDouble();
                if (value<=best) continue;
                best=value;
                slot=cell;
                pick=unit;
            }
        }
        return Build(Side.Computer,pick.Id,slot,out error);
    }
}
}
