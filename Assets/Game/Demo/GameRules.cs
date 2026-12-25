using UnityEngine;

namespace ClashOfKingdoms.Demo
{
    [CreateAssetMenu(menuName = "Clash of Kingdoms/Rules")]
    public sealed class GameRules : ScriptableObject
    {
        public TextAsset troops, upgrades, spells;
        public int baseGold = 100;
        public double ironWall = .15, volley = .9, cover = 1.25;
        public int strategyCooldownMs = 45900, chargeMs = 2500, holdMs = 2000;

        public RuleConfig Load() => RuleConfig.Read(troops.text, upgrades.text, spells.text, baseGold,
            ironWall, volley, cover, strategyCooldownMs, chargeMs, holdMs);
    }
}
