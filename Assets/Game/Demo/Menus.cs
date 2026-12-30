#nullable enable
using System;
using System.Linq;
using UnityEngine;

namespace ClashOfKingdoms.Demo
{
public sealed partial class KingdomsDemo
{
    private void Menu()
    {
        Box(87,111,43,3,Gold);
        Write(146,96,400,32,"C R O W N    M A R C H",17,Gold);
        Write(80,125,540,108,"铸军纪元",81,Text,TextAnchor.MiddleLeft,true);
        Write(88,240,495,35,"三族共赴暮光关。守住城门，击穿敌阵。",20,Muted);
        Write(89,303,240,25,"选择对手",16,Gold);
        for (int i=0;i<3;i++)
            if (Button(88+i*112,340,104,39,difficultyNames[i],i==(int)difficulty)) difficulty=(Difficulty)i;
        if (Button(88,402,328,58,"开 始 游 戏     →",true,true,23)) NewDeck();
        if (Button(88,478,156,44,"玩法说明")) OpenGuide();
        if (Button(260,478,156,44,"游戏设置")) OpenOptions();
        if (Button(88,540,328,40,"退出游戏")) Application.Quit();
        Write(88,650,495,36,"暮光关   /   夺门战      ·      v"+Application.version+"      ·      F11 切换全屏",15,Muted);
    }

    private void Deck()
    {
        Box(0,0,1280,720,Fade(Ink,.88f));
        Write(42,18,300,56,"组建军团",34,Text,TextAnchor.MiddleLeft,true);
        int melee=hand.Count(x=>rules.Units[x].Range==RangeClass.Melee);
        int ranged=hand.Count-melee;
        bool legal=DeckValidator.Validate(rules,hand,out _);
        Write(242,24,680,48,$"已选  {hand.Count} / 7        近战  {melee}       远程  {ranged}       ·       {difficultyNames[(int)difficulty]}难度",19,Gold);
        if (Button(1005,28,102,37,"清空")) hand.Clear();
        if (Button(1116,28,122,37,"返回")) page=Page.Menu;
        for (int j=0;j<3;j++)
        {
            int y=94+j*153;
            Box(43,y,4,139,colors[j]);
            Center(48,y,36,139,races[j][0]+"\n"+races[j][1],20,colors[j],true);
            for (int i=0;i<7;i++)
            {
                int x=88+i*165;
                string id=$"{"HEO"[j]}{i+1}";
                var u=rules.Units[id];
                var paths=rules.Evolutions[id];
                bool owned=hand.Contains(id), hover=Over(x,y,158,139);
                if (hover) focus=id;
                Frame(x,y,158,139,owned?Hex("214348"):hover?Border:Panel,owned?Mint:hover?Gold:Border);
                if (owned) { Box(x+1,y+1,25,22,Mint); Center(x+1,y+1,25,22,(hand.IndexOf(id)+1).ToString(),14,Ink,true); }
                Unit(id,x+9,y+12,56);
                Write(x+67,y+10,90,27,u.Name,17,Text,TextAnchor.MiddleLeft,true);
                Write(x+67,y+37,90,25,u.Cost+" 金",16,Gold);
                Center(x,y+66,158,22,Range(u)+" · "+u.Role,14,colors[j]);
                Center(x,y+90,158,21,paths[0].Name,14,Muted);
                Center(x,y+111,158,21,paths[1].Name,14,Muted);
                if (Tap(x,y,158,139))
                {
                    if (owned) hand.Remove(id);
                    else if (hand.Count<7) { hand.Add(id); sounds.Formation(false); }
                    else Notify("已满 7 张，先点选一张已选卡将其移除");
                }
            }
        }
        var info=rules.Units[focus];
        Write(44,548,1150,32,info.Name+"    /    "+Stats(info),17,Text);
        Write(44,582,1160,31,info.Passive+"    "+info.Description,16,Mint);
        string prompt=melee>4 ? $"请替换 {melee-4} 张近战卡" : ranged>4 ? $"请替换 {ranged-4} 张远程卡" :
            legal ? "组牌完成，确认后开始 35 秒布阵" : $"还需 {7-hand.Count} 张   ·   至少再选 {Math.Max(0,3-melee)} 近战、{Math.Max(0,3-ranged)} 远程";
        Write(44,635,720,52,prompt,19,legal?Mint:Gold);
        if (Button(775,635,178,52,"推荐阵容")) { Recommend(); sounds.Formation(false); }
        if (Button(968,635,270,52,"确认上阵     →",true,legal,20)) Begin();
    }
    private void Recommend()
    {
        hand.Clear();
        hand.AddRange(new[]{"H3","H2","O1","H4","E5","H5","O7"});
    }
    private void OpenOptions() { edit=options; back=popup; popup=Popup.Options; }
    private void OpenGuide() { back=popup; popup=Popup.Guide; }
    private void PanelTitle(string title,int width=600,int height=490)
    {
        int x=640-width/2,y=360-height/2;
        if (page==Page.Match)
        {
            Plaque(x,y,width,height);
            Box(x+12,y+12,width-24,54,Fade(Pitch,.6f));
            Glyph(Emblem.Shield,x+25,y+21,32);
            Write(x+68,y+11,width-145,50,title,24,Ivory,TextAnchor.MiddleLeft,true);
            Box(x+12,y+66,width-24,2,Bronze);
        }
        else
        {
            Frame(x-4,y-4,width+8,height+8,Ink,Border);
            Frame(x,y,width,height,Panel,Gold);
            Box(x+24,y+70,width-48,1,Border);
            Write(x+29,y+11,width-120,50,title,25,Text,TextAnchor.MiddleLeft,true);
        }
        if (Button(x+width-62,y+17,38,36,"×")) Cancel();
    }
    private void Dialog()
    {
        switch (popup)
        {
            case Popup.Guide:
                PanelTitle("暮光关   /   玩法说明",780,574);
                string[] lines={
                    "组牌    从三族选 7 张不同的卡。近战与远程必须为 3∶4 或 4∶3。",
                    "布阵    选下方兵种，点击己方空格。35 秒后出兵，之后每 27 秒增援。",
                    "共鸣    同列连续三近加盾，三远缩短攻击间隔。左远右近强化远程首击。",
                    "进化    点石像选路线，首次付款锁线。首产前可移，首产后出售退半价。",
                    "交战    普通克中甲，穿刺克轻甲，魔法克重甲。士兵自动施放已学技能。",
                    "夺门    穿过敌门扣 1 至 3 点生命。先归零者负，50 轮后比较余血。",
                    "法术    每张购买一次，再选卡点战场。冲锋与固守只影响家园内的友军。",
                    "视角    拖动战场或点小地图。右键或 Esc 取消操作，空闲时 Esc 暂停。"
                };
                for(int i=0;i<lines.Length;i++) Write(286,162+i*48,714,43,lines[i],17,i%2==0?Text:Muted);
                if (Button(285,575,330,44,"重看布阵引导")) { tutorial=true; guideStep=0; Cancel(); }
                if (Button(635,575,354,44,"知道了",true)) Cancel();
                break;
            case Popup.Options:
                PanelTitle("游戏设置",960);
                int Volume(string name,int value,int y)
                {
                    Write(210,y,104,38,name,17,Text);
                    if (Button(312,y,42,38,"−",false,value>0)) value=Math.Max(0,value-10);
                    Center(356,y,82,38,value+"%",17,Gold);
                    if (Button(440,y,42,38,"+",false,value<100)) value=Math.Min(100,value+10);
                    return value;
                }
                int percent=(int)Math.Round(edit.Volume*100);
                int master=Volume("总音量",percent,264);
                edit=edit with
                {
                    Volume=master==percent?edit.Volume:master/100d,
                    BattleVolume=Volume("战斗音效",edit.BattleVolume,318),
                    MusicVolume=Volume("战场配乐",edit.MusicVolume,372),
                    NoticeVolume=Volume("回合提示",edit.NoticeVolume,426)
                };
                Write(210,199,272,38,"声音",19,Gold,TextAnchor.MiddleLeft,true);
                Write(520,199,504,38,"显示与战斗",19,Gold,TextAnchor.MiddleLeft,true);
                Write(520,264,132,39,"窗口分辨率",18,Text);
                if (Button(660,264,364,39,$"{edit.Width} × {edit.Height}"))
                    edit=edit.Width==1280 ? edit with { Width=1920,Height=1080 } : edit with { Width=1280,Height=720 };
                bool Toggle(string name,bool value,int y)
                {
                    Write(520,y,132,38,name,18,Text);
                    return Button(660,y,364,38,value?"开启":"关闭",value) ? !value : value;
                }
                Write(520,318,132,38,"全屏    F11",18,Text);
                if (Button(660,318,364,38,options.Fullscreen?"退出全屏":"进入全屏",options.Fullscreen))
                    ToggleFullscreen();
                edit=edit with { ShowDamage=Toggle("伤害数字",edit.ShowDamage,372),
                    ScreenShake=Toggle("突破震动",edit.ScreenShake,426) };
                if (Button(380,506,499,53,"保存设置",true))
                {
                    if (!store.Save(edit,out string message)) Notify(message);
                    else { options=edit; ApplySettings(); Cancel(); Notify("设置已保存"); }
                }
                break;
            case Popup.Pause:
                PanelTitle("战局暂停");
                if (Button(390,209,500,48,"继续游戏",true)) Cancel();
                if (Button(390,275,500,48,"玩法说明")) OpenGuide();
                if (Button(390,341,500,48,"游戏设置")) OpenOptions();
                if (Button(390,407,500,48,"重新组牌")) { restart=true; popup=Popup.Leave; }
                if (Button(390,473,500,48,"返回主菜单")) { restart=false; popup=Popup.Leave; }
                break;
            case Popup.Analytics:
                AnalyticsDialog();
                break;
            case Popup.Leave:
                PanelTitle("放弃当前战局？",600,260);
                Center(369,319,542,54,"离开将清空本局卡组、石像和战报。",18,Text);
                if (Button(374,403,250,48,"取消")) Cancel();
                if (Button(655,403,250,48,restart?"重新组牌":"返回主菜单",true))
                { NewDeck(); if (!restart) page=Page.Menu; }
                break;
            default: MatchDialog(); break;
        }
    }
    private bool restart;

    private void AnalyticsDialog()
    {
        var report = game.Report;
        if (report == null) { Cancel(); return; }
        PanelTitle("战局数据中心   /   英雄平衡观测",1180,680);
        var rows = report.Heroes.Where(x => x.Side == analyticsSide).ToArray();
        var sideName = analyticsSide == Side.Player ? "我方军团" : "敌方军团";
        var sideColor = Team(analyticsSide);
        if (Button(85,106,180,38,"我方军团",analyticsSide==Side.Player)) analyticsSide=Side.Player;
        if (Button(275,106,180,38,"敌方军团",analyticsSide==Side.Computer)) analyticsSide=Side.Computer;
        Write(478,104,700,42,$"{sideName}   ·   出兵 {rows.Sum(x=>x.Spawned)} 名   ·   总伤害 {rows.Sum(x=>x.DamageDone):N0}   ·   总治疗 {rows.Sum(x=>x.HealingDone):N0}",16,sideColor,TextAnchor.MiddleLeft,true);
        var headers = new[] { "兵种 / 定位", "出兵数", "总伤害", "总治疗", "总承伤", "护盾吸收", "增益次数", "增益分", "击杀", "单兵贡献 ↓" };
        var widths = new[] { 204, 76, 106, 100, 100, 100, 86, 86, 68, 200 };
        var left = 78;
        var headerY = 150;
        for (var i=0;i<headers.Length;i++)
        {
            Center(left,headerY,widths[i],28,headers[i],14,i==headers.Length-1?Gold:Muted,true);
            left += widths[i];
        }
        var maxImpact = rows.FirstOrDefault()?.ImpactPerUnit ?? 0;
        for (var row=0;row<rows.Length;row++)
        {
            var hero = rows[row];
            var y = 182 + row * 51;
            var bg = row % 2 == 0 ? Fade(Ink,.42f) : Fade(Panel,.58f);
            Box(72,y,1136,47,bg);
            Unit(hero.UnitId,84,y+5,38);
            Write(132,y+2,126,22,hero.Name,16,Text,TextAnchor.MiddleLeft,true);
            Write(132,y+24,126,18,$"{hero.Role} · {hero.Cost}金",12,Muted);
            var values = new[] { hero.Spawned, hero.DamageDone, hero.HealingDone, hero.DamageTaken,
                hero.ShieldedDamage, hero.BuffApplications, hero.BuffScore, hero.Kills };
            left = 78 + widths[0];
            for (var i=0;i<values.Length;i++)
            {
                Center(left,y+3,widths[i+1],40,values[i].ToString("N0"),16,i==1?Gold:i==2?Mint:i==6?Amber:Text,true);
                left += widths[i+1];
            }
            Box(left+8,y+19,104,8,Fade(Border,.75f));
            if (maxImpact>0) Box(left+8,y+19,104*(float)(hero.ImpactPerUnit/maxImpact),8,sideColor);
            Center(left+114,y+3,86,40,hero.ImpactPerUnit.ToString("N2"),16,Gold,true);
        }
        var summaryY = 182 + Math.Max(rows.Length,1) * 51 + 7;
        Box(72,summaryY,1136,90,Fade(Pitch,.55f));
        var topDamage = rows.OrderByDescending(x=>x.DamageDone).FirstOrDefault();
        var topTank = rows.OrderByDescending(x=>x.DamageTaken+x.ShieldedDamage).FirstOrDefault();
        var topSupport = rows.OrderByDescending(x=>x.HealingDone+x.BuffScore).FirstOrDefault();
        Write(94,summaryY+5,1090,24,"本局累计表现",16,Gold,TextAnchor.MiddleLeft,true);
        Write(94,summaryY+37,1090,24,$"最高输出   {topDamage?.Name ?? "—"}  {topDamage?.DamageDone ?? 0:N0}     ·     最强承伤   {topTank?.Name ?? "—"}  {((topTank?.DamageTaken ?? 0)+(topTank?.ShieldedDamage ?? 0)):N0}     ·     最强辅助   {topSupport?.Name ?? "—"}  {((topSupport?.HealingDone ?? 0)+(topSupport?.BuffScore ?? 0)):N0}",15,Text);
        Write(94,summaryY+62,1090,24,"单兵贡献 =（总伤害 + 有效治疗 + 护盾吸收 + 增益分）÷ 该兵种出兵数。所有已出兵的单位均计入平均值。",14,Muted);
        if (Button(495,summaryY+99,290,42,"返回结算页",true)) Cancel();
    }

    private void Results()
    {
        var report=game.Report!;
        Box(0,0,1280,720,Fade(Pitch,.72f));
        var winner=report.Outcome.Winner;
        Center(0,42,1280,80,winner==null?"双方战平":winner==Side.Player?"夺门胜利":"城门失守",50,winner==Side.Computer?Red:Gold,true);
        Center(0,126,1280,41,$"{(report.Outcome.Kind==OutcomeKind.Deadline?"五十回合结束":"阵营生命归零")}    /    第 {report.Wave} 波    /    {TimeSpan.FromMilliseconds(report.DurationMs):mm\\:ss}",20,Text);
        for(int i=0;i<2;i++)
        {
            var r=report.Sides[i];
            int x=115+i*540;
            Plaque(x,202,510,337,i==0?Trim.Blue:Trim.Red);
            Center(x,215,510,48,i==0?"我方军团":"敌方军团",26,Team(r.Side),true);
            var log=report.Ledger.Where(e=>e.Side==r.Side).ToArray();
            int GoldOf(LedgerKind k) => log.Where(e=>e.Kind==k).Sum(e=>e.Applied);
            string[] lines={
                $"余血 {r.Hp}     石像 {r.Statues}     出兵 {r.Spawned}     击杀 {r.Kills}     突破 {r.Breaches}",
                $"初始 {7*rules.BaseGold}     回合 +{GoldOf(LedgerKind.RoundReward)}     击杀 +{GoldOf(LedgerKind.KillReward)}",
                $"逆风补给 +{GoldOf(LedgerKind.ComebackBonus)}     突破 +{GoldOf(LedgerKind.BreachReward)}     退款 +{GoldOf(LedgerKind.SellRefund)}",
                $"建造 −{GoldOf(LedgerKind.Build)}     进化 −{GoldOf(LedgerKind.Upgrade)}     法术 −{GoldOf(LedgerKind.Spell)}",
                $"溢出 {log.Sum(e=>e.Overflow)}     结余 {r.Gold} 金"
            };
            for(int j=0;j<lines.Length;j++) Center(x,277+j*47,510,37,lines[j],17,j==4?Gold:Text);
        }
        if (Button(95,586,250,56,"返回主菜单")) { NewDeck(); page=Page.Menu; }
        if (Button(355,586,250,56,"回合战报")) OpenReport();
        if (Button(615,586,250,56,"战局数据中心")) { analyticsSide=Side.Player; popup=Popup.Analytics; }
        if (Button(875,586,250,56,"再来一局",true)) NewDeck();
    }
}
}
