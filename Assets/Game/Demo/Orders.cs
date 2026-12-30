#nullable enable
using System;
using System.Linq;
using UnityEngine;

namespace ClashOfKingdoms.Demo
{
public sealed partial class KingdomsDemo
{
    private static readonly Rect TutorialButton=new(1172,580,92,40);
    private bool tutorialPressed;

    private bool HandleTutorialButton(EventType type)
    {
        if (type==EventType.MouseDown) tutorialPressed=tutorial && TutorialButton.Contains(mouse);
        if (!tutorialPressed) return false;
        if (type!=EventType.MouseUp) return true;
        tutorialPressed=false;
        if (!TutorialButton.Contains(mouse)) return true;
        tutorial=false;
        ClearSelection();
        PlayerPrefs.SetInt("intro",1);
        PlayerPrefs.Save();
        Notify(guideStep==4?"新手引导已完成":"已跳过新手引导");
        return true;
    }

    private void HandBar()
    {
        Plaque(14,580,366,40);
        Glyph(Emblem.Coin,26,587,22);
        Write(53,580,87,36,$"{Player.Gold} 金",17,Amber,TextAnchor.MiddleLeft,true);
        var nextReward=Economy.RoundReward(rules.BaseGold,Math.Max(1,game.Wave));
        var comebackBonus=Economy.ComebackRoundBonus(nextReward,Player.Hp,Enemy.Hp);
        Write(141,580,115,36,comebackBonus>0?$"下轮 +{nextReward + comebackBonus} (+{comebackBonus})":$"下轮 +{nextReward}",15,Ivory);
        Glyph(Emblem.Castle,263,588,20);
        Write(291,580,83,36,$"{Player.Statues.Count} / {RuleConfig.GridCapacity}",16,Ivory);
        string hint=spell!=null ? spell.Name+"    "+spell.Detail+"    点击战场施放" :
            previewText!="" ? previewText : moving!=null ? "点击空格移动，右键取消" :
            selected!="" ? $"已选{rules.Units[selected].Name}    点击空格建造，右键取消" :
            "点选石像进化或出售   ·   拖动查看战场   ·   右键取消";
        Plaque(14,618,133,98,Over(14,618,133,98)?Trim.Active:Trim.Plain);
        Glyph(Emblem.Switch,63,634,34);
        Center(16,671,129,29,tactics?"兵种卡牌":"法术与策略",16,Amber,true);
        if (Tap(14,618,133,98))
        {
            ClearSelection();
            switchTime=Time.unscaledTime;
            tactics=!tactics;
        }
        float phase=Mathf.Clamp01((Time.unscaledTime-switchTime)/.25f);
        float y=618+108*(1-Mathf.Abs(phase*2-1));
        bool cards=phase<.5f?!tactics:tactics;
        bool overTutorial=tutorial && TutorialButton.Contains(mouse);
        for(int i=0;i<7;i++)
        {
            int x=157+158*i;
            bool hover=!overTutorial && Over(x,y,150,98);
            if (!cards)
            {
                var u=rules.Units[hand[i]];
                bool active=selected==u.Id;
                BattleCard(x,y,active,hover,Race(u.Id) switch { 0=>Trim.Blue,1=>Trim.Green,_=>Trim.Red });
                Unit(u.Id,x+10,y+10,52);
                Write(x+65,y+11,80,26,u.Name,16,active?Pitch:Ivory,TextAnchor.MiddleLeft,true);
                Write(x+65,y+37,80,22,Range(u),14,active?Pitch:colors[Race(u.Id)]);
                if (game.Wave<50) Glyph(Emblem.Coin,x+38,y+67,18);
                Center(x+(game.Wave==50?0:18),y+63,game.Wave==50?150:134,24,game.Wave==50?"禁止建造":$"{u.Cost} 金",15,
                    active?Pitch:game.Wave==50 || u.Cost>Player.Gold?Red:Amber,true);
                if (hover) hint=u.Passive+"    "+u.Description;
                if (phase==1 && hover && Tap(x,y,150,98))
                {
                    ClearSelection();
                    if (game.Wave==50) Notify("末轮不再出兵");
                    else if (!active) { selected=u.Id; offset=0; }
                }
            }
            else
            {
                var card=i<5?rules.Spells[(SpellKind)i]:null;
                bool owned=card==null || game.Owns(Side.Player,card.Kind);
                long cd=card!=null?game.Remaining(Side.Player,card.Kind):game.GetStrategyCooldownRemaining(Side.Player);
                bool active=spell!=null && spell==card;
                BattleCard(x,y,active,hover,card==null?Trim.Blue:owned?Trim.Green:Trim.Plain);
                Icon(i,x+10,y+11,50);
                Write(x+63,y+12,83,25,card?.Name ?? (i==5?"冲锋":"固守"),18,active?Pitch:Ivory,TextAnchor.MiddleLeft,true);
                Write(x+63,y+39,82,22,card==null?"策略":"法术",14,active?Pitch:Steel);
                Center(x,y+63,150,24,!owned?$"购买  {card!.Price} 金":cd>0?$"{cd/1000d:0.0} 秒":"可施放",15,active?Pitch:owned?cd>0?Steel:Mint:Amber);
                if (hover) hint=card!=null ? $"{card.Detail}  ·  半径 {card.Radius:0.##} 格  ·  冷却 {card.CooldownMs/1000} 秒" :
                    i==5 ? "家园内友军移速翻倍 2.5 秒，策略共享 45.9 秒冷却" : "家园内友军停移 2 秒，仍可攻击，策略共享 45.9 秒冷却";
                if (phase==1 && hover && Tap(x,y,150,98))
                {
                    ClearSelection();
                    if (cd>0) Notify("冷却尚未结束");
                    else if (card==null)
                    {
                        if (!game.UseStrategy(Side.Player,(StrategyKind)(i-5),out string reason)) Notify(reason);
                        else Notify(i==5?"冲锋！":"全军固守");
                    }
                    else if (!owned) { purchase=card; popup=Popup.Purchase; }
                    else if (!active) spell=card;
                }
            }
        }
        bool notice=Time.unscaledTime<toastUntil && status!="";
        bool teach=tutorial && popup==Popup.None;
        if (notice) hint=status;
        Plaque(386,580,teach?782:878,40);
        if (teach)
        {
            if (game.Wave>=1 && guideStep<2) guideStep=2;
            if (game.Wave>=2 && guideStep==3 && offset<.5f) guideStep=4;
            string tip=guideStep switch
            {
                0=>"①  先选远程建在后方，再紧贴右侧放一名近战，组成掩护阵。",
                1=>"②  掩护已生效。等待首波，观察士兵在石像原地出现。",
                2=>"③  按住战场向左拖，跟随士兵查看交战和突破。",
                3=>"④  点击顶部「返回家园」，观察第二波增援。",
                _=>"教学完成。点石像可进化，点击法术与策略可购买法术。"
            };
            if (!notice && previewText=="" && spell==null && moving==null && !tactics && (mouse.y<600 || overTutorial)) hint=tip;
            if (repaint) Button(TutorialButton.x,TutorialButton.y,TutorialButton.width,TutorialButton.height,
                guideStep==4?"完成":"跳过",false,true,14);
        }
        Center(394,579,teach?766:862,37,hint,16,notice?Amber:Ivory);
    }
    private Spell purchase=null!;
    private void OpenReport() { reportIndex=game.Rounds.Count/2-1; popup=Popup.Report; }
    private void MatchDialog()
    {
        switch (popup)
        {
            case Popup.Report:
                PanelTitle($"第 {reportIndex+1} 回合   /   战报",800,372);
                string[] columns={"阵营","回合金","逆风补给","击杀金","突破金","突破人数","损失生命"};
                for(int i=0;i<7;i++) Center(203+i*137,264,132,35,columns[i],17,Muted);
                for(int j=0;j<2;j++)
                {
                    var row=game.Rounds[2*reportIndex+j];
                    string[] values={j==0?"我方":"敌方","+"+row.Reward,"+"+row.ComebackGold,"+"+row.Kills,"+"+row.BreachGold,row.Breaches.ToString(),"−"+row.LostHp};
                    for(int i=0;i<7;i++) Center(203+i*137,308+j*47,132,40,values[i],18,Team(row.Side));
                }
                if (Button(274,453,214,49,"上一回合",false,reportIndex>0)) reportIndex--;
                if (Button(533,453,214,49,"返回",true)) Cancel();
                if (Button(792,453,214,49,"下一回合",false,reportIndex+1<game.Rounds.Count/2)) reportIndex++;
                break;
            case Popup.Purchase:
                PanelTitle("购买法术   /   "+purchase.Name,600,346);
                Center(354,285,572,36,purchase.Detail,19,Text);
                Center(354,332,572,38,$"范围 {purchase.Radius:0.##} 格    ·    冷却 {purchase.CooldownMs/1000} 秒    ·    本局永久持有",17,Muted);
                if (Button(370,423,225,54,"取消")) Cancel();
                if (Button(612,423,294,54,$"支付 {purchase.Price} 金",true))
                {
                    if (game.BuySpell(Side.Player,purchase.Kind,out string error)) { Cancel(); spell=purchase; Notify("已购买，请选择施放区域"); }
                    else Notify(error);
                }
                break;
            case Popup.Statue: StatueDialog(); break;
            case Popup.Sell:
                int refund=rules.Units[statue.UnitId].Cost/(statue.HasSpawned?2:1);
                PanelTitle("出售石像",600,304);
                Center(350,303,580,46,$"返还 {refund} 金，进化费用不退。在场士兵继续作战。",18,Text);
                if (Button(373,400,240,50,"取消")) Cancel();
                if (Button(643,400,260,50,"确认出售",true))
                {
                    if (!game.Sell(Side.Player,statue.Id,quote,out string reason)) Notify(reason);
                    else { popup=Popup.None; ClearSelection(); Notify($"已返还 {refund} 金"); }
                }
                break;
            case Popup.Evolve:
                var tier=path.Tiers[statue.EvolutionTier];
                PanelTitle(path.Name+"   /   "+tier.Name,700,378);
                Center(315,260,650,55,$"{tier.Bonus}    ·    {tier.Condition}    ·    冷却 {tier.CooldownMs/1000} 秒",15,Mint);
                Center(315,315,650,72,tier.Effect,tier.Effect.Length>94?14:16,Text);
                Center(315,386,650,36,$"路线将锁定，最早在第 {game.Wave+1} 波生效。",17,Gold);
                if (Button(329,454,270,51,"取消")) Cancel();
                if (Button(621,454,330,51,$"支付 {tier.Price} 金并进化",true,game.Wave<50))
                {
                    if (!game.Evolve(Side.Player,statue.Id,path.Id,statue.EvolutionTier+1,out string message)) Notify(message);
                    else { sounds.Formation(true); popup=Popup.Statue; Notify(message); }
                }
                break;
            case Popup.Unit:
                var s=person;
                var u=s.Definition;
                PanelTitle(u.Name+"   /   "+(s.Alive?"战斗详情":"已离场"),680,480);
                Unit(s.King!=null?"H1":s.BearForm?"E6_Bear":u.Id,347,217,94);
                Write(468,213,470,40,$"{s.Route?.Name ?? "基础形态"}   {s.Tier} 阶     ·     {Formations(s.FormationIds)}",19,Gold);
                Write(468,264,464,43,$"生命 {s.Hp} / {s.MaxHp}     护盾 {s.TotalShield}",19,Text);
                Write(342,326,604,38,$"{AttackName(u)} {s.CurrentAttack:0.#}      {ArmorName(u)} {s.CurrentArmor}      攻速 {s.Rate:0.##}      {AttackRange(u)}",18,Text);
                Write(342,371,604,68,u.Passive+"    "+u.Description,17,Mint);
                string skills=s.Route==null?"尚未习得主动技能":string.Join("   /   ",s.Route.Tiers.Take(s.Tier).Select((a,i)=>
                    a.Name+" "+(a.CooldownMs==0?"被动":s.Ready[i]>game.NowMs?$"{(s.Ready[i]-game.NowMs)/1000d:0.0}s":"就绪")));
                Write(342,451,604,52,skills,16,Muted);
                if (Button(344,520,592,45,"返回战场",true)) Cancel();
                break;
        }
    }

    private void StatueDialog()
    {
        var u=rules.Units[statue.UnitId];
        int level=statue.EvolutionTier;
        var routes=rules.Evolutions[u.Id];
        if (level>0) u=routes.Single(r=>r.Id==statue.EvolutionRouteId).Tiers[level-1].Apply(u);
        PanelTitle($"{u.Name}石像    ·    {level} 阶     /     {Formations(preview[statue.Cell])}",1080,654);
        Unit(u.Id,145,115,64);
        Write(227,108,885,34,$"{Stats(u)}     ·     造价 {u.Cost} 金     ·     突破 {Economy.BreachDamage(u.Id)} 点",17,Text);
        Write(227,144,885,39,u.Passive+"    "+u.Description,16,Mint);
        for(int i=0;i<2;i++)
        {
            int x=134+i*516;
            var route=routes[i];
            bool locked=level!=0 && statue.EvolutionRouteId!=route.Id;
            Plaque(x,196,496,380,locked?Trim.Plain:i==0?Trim.Blue:Trim.Green);
            Write(x+18,207,456,36,route.Name+(locked?"   ·   路线已关闭":level>0?"   ·   已锁定":""),19,locked?Muted:Gold);
            for(int j=0;j<route.Tiers.Count;j++)
            {
                var t=route.Tiers[j];
                int gap=261/route.Tiers.Count;
                int y=251+j*gap;
                Write(x+18,y,461,21,$"{j+1} 阶  {t.Price} 金  /  {t.Name} {t.CooldownMs/1000}s  ·  {t.Condition}",14,
                    locked?Muted:j<level?Mint:Text);
                Write(x+18,y+21,460,gap-21,t.Bonus+" · "+t.Effect,route.Tiers.Count==3?12:14,Muted,TextAnchor.UpperLeft);
            }
            bool full=level>=route.Tiers.Count;
            int price=full?0:route.Tiers[level].Price;
            string title=locked?"不可改线":full?"已满阶":game.Wave==50?"末轮禁止进化":price>Player.Gold?$"差 {price-Player.Gold} 金":$"进化至 {level+1} 阶    ·    {price} 金";
            if (Button(x+17,518,462,43,title,true,!full && !locked && game.Wave<50 && price<=Player.Gold))
            { path=route; popup=Popup.Evolve; }
        }
        if (Button(134,600,240,50,statue.HasSpawned?"首产后不可移动":"免费移动",false,!statue.HasSpawned && game.Wave<50))
        { moving=statue; popup=Popup.None; }
        if (Button(389,600,240,50,$"出售   +{u.Cost/(statue.HasSpawned?2:1)} 金"))
        { quote=statue.QuoteVersion; popup=Popup.Sell; }
        if (Button(650,600,495,50,"返回战场",true)) Cancel();
    }
}
}
