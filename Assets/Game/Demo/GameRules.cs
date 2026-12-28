using UnityEngine;

namespace ClashOfKingdoms.Demo
{
    [CreateAssetMenu(menuName = "Clash of Kingdoms/Rules")]
    public sealed class GameRules : ScriptableObject
    {
        public TextAsset troops, upgrades, spells, matchRules;

        public RuleConfig Load() => RuleConfig.Read(troops.text, upgrades.text, spells.text, matchRules.text);
    }
}
