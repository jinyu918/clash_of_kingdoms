#nullable enable
using System;
using UnityEngine;

namespace ClashOfKingdoms.Demo
{
public sealed partial class KingdomsDemo
{
    private enum Trim { Plain, Blue, Red, Gold, Active, Green }
    private enum Emblem { Coin, Home, Report, Settings, Pause, Speed, Shield, Switch, Castle, Troop }
    private readonly Texture2D[] trim=new Texture2D[6];
    private Texture2D emblems=null!;
    private static readonly Color Bronze=Hex("bc925d"),Ivory=Hex("fff2cd"),Steel=Hex("d3c6af"),
        Amber=Hex("ffd37a"),Pitch=Hex("221c22"),Blue=Hex("50caff"),Vermilion=Hex("ff6543");

    private void LoadHud()
    {
        foreach (Trim t in Enum.GetValues(typeof(Trim)))
            trim[(int)t]=Resources.Load<Texture2D>("Art/Forge/Frame"+t);
        emblems=Resources.Load<Texture2D>("Art/Forge/Emblems");
    }

    private void Plaque(float x,float y,float w,float h,Trim style=Trim.Plain)
    {
        if (!repaint) return;
        var tex=trim[(int)style];
        float edge=Mathf.Min(12,h/2-1);
        for (int row=0;row<3;row++)
        for (int col=0;col<3;col++)
        {
            float left=col==0?0:col==1?edge:w-edge;
            float top=row==0?0:row==1?edge:h-edge;
            var rect=new Rect(x+left,y+top,col==1?w-2*edge:edge,row==1?h-2*edge:edge);
            var uv=new Rect((col==0?0:col==1?6:22)/28f,(row==0?20:row==1?6:0)/26f,
                (col==1?16:6)/28f,(row==1?14:6)/26f);
            GUI.DrawTextureWithTexCoords(rect,tex,uv);
        }
    }

    private void Glyph(Emblem icon,float x,float y,float size=24)
    {
        if (repaint) Atlas(emblems,(int)icon,10,1,x,y,size,size);
    }

    private bool Tool(int x,int y,Emblem icon,string text,bool enabled=true,int w=50,int h=48)
    {
        bool hover=enabled && Over(x,y,w,h);
        if (repaint) GUI.color=enabled?Color.white:Fade(Color.white,.72f);
        Plaque(x,y,w,h,hover?Trim.Active:Trim.Plain);
        Glyph(icon,x+(w-28)/2,y+(h-28)/2-2,28);
        if (repaint) GUI.color=Color.white;
        if (Over(x,y,w,h))
        {
            int tx=x<640?x:x+w-110;
            Frame(tx,112,110,28,Pitch,Bronze);
            Center(tx,111,110,28,text,14,Text);
        }
        return enabled && Tap(x,y,w,h);
    }

    private void Header()
    {
        MiniMap();
        TeamStatus(Player,222);
        TeamStatus(Enemy,850);
        if (Tool(10,10,Emblem.Home,"返回家园")) offset=0;
        if (Tool(64,10,Emblem.Report,game.Rounds.Count>0?"回合战报":"暂无战报",game.Rounds.Count>0)) OpenReport();
        if (Tool(170,10,Emblem.Report,game.Report!=null?"战局数据中心":"对局数据",game.Report!=null)) { analyticsSide=Side.Player; popup=Popup.Analytics; }
        if (Tool(1166,10,Emblem.Settings,"游戏设置")) OpenOptions();
        if (Tool(1220,10,Emblem.Pause,"暂停")) popup=Popup.Pause;
        if (Button(1166,60,104,40,$"速度   ×{matchClock.Speed}",false,true,15)) matchClock.CycleSpeed();

        string phase=game.Wave==0?"准备布阵":$"第 {game.Wave} / 50 波";
        Plaque(502,76,276,42);
        Center(508,76,120,38,phase,16,Ivory,true);
        Box(626,87,2,16,Bronze);
        Center(629,76,141,38,$"{(game.Wave==50?"终局":"出兵")}  {game.UntilBoundary/1000d:0.0} 秒",16,Amber,true);
    }

    private void TeamStatus(SideState army,int x)
    {
        bool own=army.Side==Side.Player;
        var color=Team(army.Side);
        Plaque(x,8,208,74,own?Trim.Blue:Trim.Red);
        Write(x+15,15,62,22,own?"我方":"敌方",16,Ivory,TextAnchor.MiddleLeft,true);
        Write(x+70,15,122,22,$"{army.Hp} / {RuleConfig.InitialHp}",16,Ivory,TextAnchor.MiddleRight,true);
        Box(x+14,38,180,10,Pitch);
        float progress=176f*army.Hp/RuleConfig.InitialHp;
        Box(x+16,40,progress,6,color);
        Box(x+16,40,progress,2,own?Hex("bcf3ff"):Hex("ffce92"));
        for(int i=1;i<10;i++) Box(x+16+Mathf.Round(17.6f*i),40,2,6,Fade(Pitch,.5f));
        Center(x+10,48,188,24,$"在场  {army.Soldiers.Count}     石像  {army.Statues.Count}",14,Ivory);
    }

    private void BattleCard(int x,float y,bool active,bool hover,Trim style)
    {
        Plaque(x,y,150,98,active?Trim.Gold:hover?Trim.Active:style);
        Box(x+10,y+62,130,2,active?Pitch:Fade(Bronze,.65f));
        if (active)
        {
            Box(x+63,y-4,24,4,Pitch);
            Box(x+67,y-6,16,4,Amber);
            Box(x+71,y-10,8,4,Amber);
        }
    }
}
}
