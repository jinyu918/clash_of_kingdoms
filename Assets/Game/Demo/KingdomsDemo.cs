#nullable enable
using System;
using UnityEngine;
using ClashOfKingdoms;

namespace ClashOfKingdoms.Demo
{

public sealed class KingdomsDemo : MonoBehaviour
{
    private GameController? _game;
    private bool _paused;
    private string _status = "等待开始";
    private float _timeScale = 1f;
        private string _selectedUnit = "H3";
        private Difficulty _difficulty = Difficulty.Normal;
        private UserSettings _settings = UserSettings.Default;

    private void Awake()
    {
        _game = NewGame();
            _settings = new SettingsStore().Load();
            Screen.fullScreen = _settings.Fullscreen;
            Screen.SetResolution(_settings.Width, _settings.Height, _settings.Fullscreen);
    }

    private void Update()
    {
        if (_game == null || _paused) return;
        _game.Advance(Mathf.RoundToInt(Time.deltaTime * 1000f * _timeScale));
    }

    private void OnGUI()
    {
        if (_game == null) return;
        var player = _game.GetSide(Side.Player);
        var computer = _game.GetSide(Side.Computer);
        GUILayout.BeginArea(new Rect(24, 24, 480, Screen.height - 48), GUI.skin.box);
        GUILayout.Label("铸军纪元 · 第一个可交付版本");
        GUILayout.Label($"阶段：{_game.Phase}    模拟时间：{_game.NowMs / 1000f:0.0}s    波次：{_game.Wave}/50");
        GUILayout.Label($"玩家 生命 {player.Hp}    金币 {player.Gold}    石像 {player.Statues.Count}    士兵 {player.Soldiers.Count}");
        GUILayout.Label($"电脑 生命 {computer.Hp}    金币 {computer.Gold}    石像 {computer.Statues.Count}    士兵 {computer.Soldiers.Count}");
            if (_game.Outcome is { } outcome) GUILayout.Label($"结果：{outcome.Kind}    获胜方：{outcome.Winner?.ToString() ?? "平局"}");
            if (_game.CombatEvents.Count > 0)
            {
                var last = _game.CombatEvents[^1];
                GUILayout.Label($"最近事件：{(last.Breach ? "突破" : "击杀")} {last.UnitId} @ {last.AtMs / 1000f:0.0}s");
            }
        GUILayout.Space(10);
        GUILayout.Label("规则验证场景，未接入正式美术和完整 UI。");
        GUILayout.BeginHorizontal();
            if (GUILayout.Button(_selectedUnit == "H3" ? "✓ 骑士" : "骑士", GUILayout.Height(32))) _selectedUnit = "H3";
            if (GUILayout.Button(_selectedUnit == "H4" ? "✓ 弓箭手" : "弓箭手", GUILayout.Height(32))) _selectedUnit = "H4";
        GUILayout.EndHorizontal();
            GUILayout.Label($"当前选择：{_selectedUnit}。点击空格建造");
            GUILayout.BeginHorizontal();
            if (GUILayout.Button($"难度：{_difficulty}")) _difficulty = _difficulty == Difficulty.Hard ? Difficulty.Easy : _difficulty + 1;
            if (GUILayout.Button("电脑建造")) _status = _game.ComputerAct(_difficulty, out var aiError) ? $"电脑按 {_difficulty} 难度建造" : aiError;
            GUILayout.EndHorizontal();
            DrawGrid(player);
        GUILayout.BeginHorizontal();
        if (GUILayout.Button("推进 1 秒")) _game.Advance(1_000);
        if (GUILayout.Button("推进到下一波")) AdvanceToNextWave();
        if (GUILayout.Button(_paused ? "恢复" : "暂停")) _paused = !_paused;
        GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("冲锋")) UseStrategy(StrategyKind.Charge);
            if (GUILayout.Button("固守")) UseStrategy(StrategyKind.Hold);
            GUILayout.Label($"策略冷却：{_game.GetStrategyCooldownRemaining(Side.Player) / 1000f:0.0}s");
            GUILayout.EndHorizontal();
        GUILayout.BeginHorizontal();
        if (GUILayout.Button("速度 1x")) _timeScale = 1f;
        if (GUILayout.Button("速度 4x")) _timeScale = 4f;
        if (GUILayout.Button("重开")) Restart();
        GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            GUILayout.Label($"分辨率：{_settings.Width}x{_settings.Height}");
            if (GUILayout.Button("切换分辨率")) ToggleResolution();
            if (GUILayout.Button("保存设置")) SaveSettings();
            GUILayout.EndHorizontal();
        GUILayout.Label($"状态：{_status}");
        GUILayout.EndArea();
    }

    private static GameController NewGame()
    {
        var game = new GameController(Resources.Load<GameRules>("GameRules").Load(), new System.Random(7));
        game.ConfirmDeck(new[] { "H1", "H2", "H3", "H4", "H5", "H6", "H7" }, Difficulty.Normal, out _);
        return game;
    }

    private void Build(string unitId, Cell cell)
    {
        if (_game!.Build(Side.Player, unitId, cell, out var error)) _status = $"已建造 {unitId}，格位 {cell.Row},{cell.Col}";
        else _status = error;
    }

    private void AdvanceToNextWave()
    {
        var target = _game!.Wave == 0 ? RuleConfig.PreparationMs : RuleConfig.PreparationMs + RuleConfig.RoundMs * _game.Wave;
        _game.Advance(Math.Max(0, target - _game.NowMs));
        _status = $"推进到波次 {_game.Wave}";
    }

    private void Restart()
    {
        _game = NewGame();
        _paused = false;
        _status = "已重开";
    }

        private void UseStrategy(StrategyKind strategy)
        {
            _status = _game!.UseStrategy(Side.Player, strategy, out var error)
                ? $"已使用{(strategy == StrategyKind.Charge ? "冲锋" : "固守")}"
                : error;
        }

        private void ToggleResolution()
        {
            _settings = _settings with { Width = _settings.Width == 1920 ? 1280 : 1920, Height = _settings.Height == 1080 ? 720 : 1080 };
            Screen.SetResolution(_settings.Width, _settings.Height, _settings.Fullscreen);
        }

        private void SaveSettings()
        {
            _status = new SettingsStore().Save(_settings, out var error) ? "设置已保存" : error;
        }

        private void DrawGrid(SideState player)
        {
            for (var row = 1; row <= RuleConfig.GridRows; row++)
            {
                GUILayout.BeginHorizontal();
                for (var col = 1; col <= RuleConfig.GridColumns; col++)
                {
                    var cell = new Cell(row, col);
                    var label = player.Statues.TryGetValue(cell, out var statue) ? statue.UnitId : $"{row},{col}";
                    if (GUILayout.Button(label, GUILayout.Width(52), GUILayout.Height(28)) && statue == null) Build(_selectedUnit, cell);
                }
                GUILayout.EndHorizontal();
            }
        }
}

}
