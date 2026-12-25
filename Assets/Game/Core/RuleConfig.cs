#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace ClashOfKingdoms
{
public enum Growth { Health, Attack, Rate, Speed, Armor, Reach, Passive }
public enum SpellKind { Lightning, Frost, Heal, Barrier, Anthem }
internal static class BalanceScale
{
    public const double RangedReach = 2d/3d;
    public const double MoveSpeed = 4d/5d;
}
public sealed record Spell(SpellKind Kind, string Name, int Price, double Radius, int Power, int DurationMs, int CooldownMs)
{
    public bool Friendly => Kind != SpellKind.Lightning && Kind != SpellKind.Frost;
    public string Detail => Kind switch
    {
        SpellKind.Lightning => $"敌军受到 {Power} 点基础魔法伤害",
        SpellKind.Frost => $"敌军减速 {Power}% · {DurationMs/1000} 秒",
        SpellKind.Heal => $"受伤友军恢复 {Power} 生命",
        SpellKind.Barrier => $"友军获得 {Power} 护盾 · {DurationMs/1000} 秒",
        _ => $"友军攻击提高 {Power}% · {DurationMs/1000} 秒"
    };
}
public sealed record EvolutionRoute(string Id, string Name, IReadOnlyList<EvolutionTier> Tiers);
public sealed record EvolutionTier(string Id, int Price, Growth Stat, double Value, string Bonus,
    string Name, int CooldownMs, string Condition, string Effect)
{
    public UnitDefinition Apply(UnitDefinition unit)
    {
        int Increased(int value) => (int)Math.Floor(value * (100 + Value) / 100 + .5);
        return Stat switch
        {
            Growth.Health => unit with { MaxHp = Increased(unit.MaxHp) },
            Growth.Attack => unit with { Attack = Increased(unit.Attack) },
            Growth.Rate => unit with { AttacksPerSecond = unit.AttacksPerSecond * (1 + Value / 100) },
            Growth.Speed => unit with { Speed = unit.Speed * (1 + Value / 100) },
            Growth.Reach => unit with { Reach = unit.Reach + Value * (unit.Range==RangeClass.Ranged ? BalanceScale.RangedReach : 1) },
            Growth.Armor => unit with { Armor = unit.Armor + (int)Value },
            _ => unit
        };
    }
}

public sealed class RuleConfig
{
    public const int GridRows = 6, GridColumns = 8, MaxRounds = 50, InitialHp = 100, GoldCap = 9999;
    public const long PreparationMs = 35000, RoundMs = 27000;
    public int BaseGold { get; private init; }
    public double Wall { get; private init; }
    public double Volley { get; private init; }
    public double Cover { get; private init; }
    public int StrategyCooldownMs { get; private init; }
    public int ChargeMs { get; private init; }
    public int HoldMs { get; private init; }
    public IReadOnlyDictionary<string, UnitDefinition> Units { get; private init; } = null!;
    public IReadOnlyDictionary<string, IReadOnlyList<EvolutionRoute>> Evolutions { get; private init; } = null!;
    public IReadOnlyDictionary<SpellKind, Spell> Spells { get; private init; } = null!;
    public IReadOnlyDictionary<AttackType, Dictionary<ArmorType,double>> Counters { get; } =
        new Dictionary<AttackType, Dictionary<ArmorType,double>>
        {
            [AttackType.Normal] = new() { [ArmorType.Light]=.8, [ArmorType.Medium]=1.3, [ArmorType.Heavy]=.9 },
            [AttackType.Pierce] = new() { [ArmorType.Light]=1.3, [ArmorType.Medium]=1, [ArmorType.Heavy]=.8 },
            [AttackType.Magic] = new() { [ArmorType.Light]=1.1, [ArmorType.Medium]=.7, [ArmorType.Heavy]=1.3 }
        };

    public static RuleConfig Read(string troops, string upgrades, string spells, int gold=100, double wall=.15,
        double volley=.9, double cover=1.25, int cooldown=45900, int charge=2500, int hold=2000)
    {
        var units = Rows(troops, 15).Select(ParseUnit).ToDictionary(x => x.Id);
        var routes = Rows(upgrades, 11).GroupBy(r => r[0]).Select(g =>
        {
            var tiers = g.Select((r,i) =>
            {
                if (int.Parse(r[2]) != i+1 || r[1] != g.First()[1]) throw new InvalidDataException(g.Key);
                return new EvolutionTier(r[0]+r[2], int.Parse(r[3]), Enum.Parse<Growth>(r[4]), Number(r[5]),
                    r[6], r[7], int.Parse(r[8])*1000, r[9], r[10]);
            }).ToArray();
            return new EvolutionRoute(g.Key, g.First()[1], tiers);
        }).GroupBy(x => x.Id.Split('-')[0]).ToDictionary(g => g.Key,
            g => (IReadOnlyList<EvolutionRoute>)g.OrderBy(x => x.Id, StringComparer.Ordinal).ToArray());
        var cards = Rows(spells,7).Select(r => new Spell(Enum.Parse<SpellKind>(r[0]),r[1],int.Parse(r[2]),
            Number(r[3]),int.Parse(r[4]),int.Parse(r[5])*1000,int.Parse(r[6])*1000)).ToDictionary(x => x.Kind);
        var rules = new RuleConfig { Units=units, Evolutions=routes, Spells=cards, BaseGold=gold, Wall=wall,
            Cover=cover, Volley=volley, StrategyCooldownMs=cooldown, ChargeMs=charge, HoldMs=hold };
        if (!rules.Validate(out var errors)) throw new InvalidDataException(string.Join(", ", errors));
        return rules;
    }
    private static double Number(string s)
    {
        var n = double.Parse(s, NumberStyles.Float, CultureInfo.InvariantCulture);
        if (!double.IsFinite(n) || n <= 0) throw new InvalidDataException(s);
        return n;
    }
    private static IEnumerable<string[]> Rows(string text, int count)
    {
        foreach (var line in text.Split('\n'))
        {
            if (string.IsNullOrWhiteSpace(line)) continue;
            var r = line.TrimEnd('\r').Split('\t');
            if (r.Length != count || r.Any(string.IsNullOrWhiteSpace)) throw new InvalidDataException(line);
            yield return r;
        }
    }
    private static UnitDefinition ParseUnit(string[] r)
    {
        var range=r[2] switch { "近战"=>RangeClass.Melee, "远程" or "远程飞行"=>RangeClass.Ranged,
            _=>throw new InvalidDataException(r[2]) };
        return new UnitDefinition(r[0],r[1],r[0][0] switch
            { 'H'=>"人类", 'E'=>"精灵", 'O'=>"兽族", _=>throw new InvalidDataException(r[0]) },
            range,int.Parse(r[4]),int.Parse(r[5]),int.Parse(r[6]),Number(r[7]),
            Number(r[8])*BalanceScale.MoveSpeed,Number(r[9])*(range==RangeClass.Ranged?BalanceScale.RangedReach:1),
            r[10] switch { "普通"=>AttackType.Normal, "魔法"=>AttackType.Magic, "穿刺"=>AttackType.Pierce, _=>throw new InvalidDataException(r[10]) },
            r[11] switch { "轻甲"=>ArmorType.Light, "中甲"=>ArmorType.Medium, "重甲"=>ArmorType.Heavy, _=>throw new InvalidDataException(r[11]) },
            int.Parse(r[12]),r[13],r[14],r[3],r[2]=="远程飞行");
    }

    public bool Validate(out IReadOnlyList<string> issues)
    {
        var errors = new List<string>();
        if (Units.Count != 21 || Evolutions.Count != 21 || Units.Values.Count(x => x.Range == RangeClass.Melee) != 10 ||
            Units.Values.Select(x => x.Speed).Distinct().Count()!=1) errors.Add("兵种表错误");
        foreach (var faction in "HEO")
        for (int i=1; i<=7; i++)
        {
            string id = $"{faction}{i}";
            if (!Units.TryGetValue(id,out var u) || u.Cost<=0 || u.MaxHp<=0 || u.Attack<=0 || u.Armor<0 ||
                !Evolutions.TryGetValue(id,out var paths) || paths.Count!=2 || paths[0].Id!=id+"-A" ||
                paths[1].Id!=id+"-B" || paths.Any(p=>p.Tiers.Count is <2 or >3 ||
                p.Tiers.Any(t=>t.Price<=0 || t.CooldownMs<=0))) errors.Add(id);
        }
        if (Evolutions.Values.SelectMany(x=>x).Sum(p=>p.Tiers.Count)!=100) errors.Add("进化表缺项");
        if (Spells.Count!=5 || Spells.Values.Any(x=>!Enum.IsDefined(typeof(SpellKind),x.Kind) ||
            x.Price<=0 || x.Power<=0 || x.CooldownMs<=0 || x.DurationMs<0 ||
            (x.Kind is SpellKind.Frost or SpellKind.Barrier or SpellKind.Anthem && x.DurationMs==0))) errors.Add("法术配置错误");
        if (BaseGold<=0 || BaseGold>GoldCap/7 || Wall<=0 || Cover<=0 || Volley<=0 || StrategyCooldownMs<=0 ||
            ChargeMs<=0 || HoldMs<=0) errors.Add("对局参数错误");
        issues=errors;
        return errors.Count==0;
    }
}
}
