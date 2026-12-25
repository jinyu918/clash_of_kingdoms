#nullable enable
using System;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;

namespace ClashOfKingdoms.Demo
{
public sealed partial class KingdomsDemo
{
    private const float Top=94, Bottom=550, Col=160, Row=76;
    private Vector2 origin;
    private float initialOffset;
    private bool dragging, down;
    private Cell? lastCell;
    private IReadOnlyDictionary<Cell,IReadOnlyList<string>> preview=null!;
    private float MapX(double x) => ((float)x-offset)*Col;
    private static float MapY(double y) => Bottom-(float)y*Row;
    private Vec2 World => new(mouse.x/Col+offset,(Bottom-mouse.y)/Row);
    private Cell HoverCell => new(1+(int)Math.Floor((mouse.y-Top)/Row),1+(int)Math.Floor(World.X));
    private bool OnMap => Over(0,Top,1280,Bottom-Top);

    private void HandleMap(Event e)
    {
        if (e.button!=0) return;
        if (e.type==EventType.MouseDown)
        {
            down=OnMap;
            dragging=false;
            origin=mouse;
            initialOffset=offset;
        }
        if (down && e.type==EventType.MouseDrag)
        {
            if (Vector2.Distance(mouse,origin)>6) dragging=true;
            if (dragging) offset=Mathf.Clamp(initialOffset+(origin.x-mouse.x)/Col,0,16);
        }
        if (!click || !down) return;
        click=false;
        down=false;
        if (dragging || !OnMap || Vector2.Distance(mouse,origin)>6)
        {
            if (dragging && guideStep==2) guideStep=3;
            dragging=false;
            return;
        }
        if (spell!=null)
        {
            if (!game.CastSpell(Side.Player,spell.Kind,World,out var reason)) { Notify(reason); return; }
            cast=spell;
            castTime=game.NowMs;
            effectAt=World;
            Notify(spell.Name+" 已生效");
            ClearSelection();
            return;
        }
        var cell=HoverCell;
        if (moving!=null || selected!="")
        {
            if (World.X>=8) { Notify("请在左侧己方家园布阵"); return; }
            if (Math.Abs(World.X-3)<.025) { Notify("传送门两侧均可建造"); return; }
            string message;
            bool success=moving!=null ? game.Move(Side.Player,moving.Id,cell,out message)
                : game.Build(Side.Player,selected,cell,out message);
            if (!success) { Notify(message); return; }
            if (moving!=null) ClearSelection();
            preview=game.Preview(Side.Player);
            lastCell=null;
            if (preview.Values.Any(x=>x.Contains("Cover")) && guideStep==0) guideStep=1;
            return;
        }
        foreach (var army in game.Sides.Values)
        foreach (var unit in army.Soldiers.Values)
        {
            if (Math.Abs(MapX(unit.Position.X)-mouse.x)>24 || Math.Abs(MapY(unit.Position.Y)-mouse.y)>25) continue;
            person=unit;
            popup=Popup.Unit;
            return;
        }
        if (Player.Statues.TryGetValue(cell,out var item))
        {
            statue=item;
            popup=Popup.Statue;
        }
    }

    private void UpdatePreview()
    {
        Cell? cell=OnMap && !dragging && World.X<8 && (selected!="" || moving!=null) ? HoverCell : (Cell?)null;
        if (Nullable.Equals(cell,lastCell)) return;
        lastCell=cell;
        previewText="";
        preview=game.Preview(Side.Player);
        if (!cell.HasValue || Player.Statues.ContainsKey(cell.Value)) return;
        var imagined=game.Preview(Side.Player,moving?.UnitId ?? selected,cell,moving?.Id ?? 0);
        var names=imagined.Where(x=>!preview.ContainsKey(x.Key) || !x.Value.SequenceEqual(preview[x.Key]))
            .SelectMany(x=>x.Value).Distinct().ToArray();
        if (names.Length>0) previewText="可组成 "+Formations(names)+"   ·   金框为受益石像";
        preview=imagined;
    }
    private void DrawBattle()
    {
        UpdatePreview();
        var before=GUI.matrix;
        if (Time.unscaledTime<shakeUntil) GUI.matrix=before*Matrix4x4.Translate(new Vector3(Mathf.Sin(Time.unscaledTime*145)*4,0,0));
        GUI.DrawTextureWithTexCoords(new Rect(0,Top,1280,Bottom-Top),pass,new Rect(offset/24,0,1f/3,1));
        if (Event.current.type==EventType.Repaint)
        {
            for (int col=1;col<=8;col++)
            for (int row=1;row<=6;row++)
            {
                if (offset<8) Tile(new Cell(row,col));
                if (offset>8 && Enemy.Statues.TryGetValue(new Cell(row,col),out var tower))
                    DrawStatue(tower,MapX(24-col+.5),Top+(row-.5f)*Row,false);
            }
            foreach (var fire in game.Fires) Circle(fire.Center,1.5,Red);
            foreach (var army in game.Sides.Values)
                foreach (var u in army.Soldiers.Values) DrawSoldier(u);
            foreach (var shot in game.Shots)
            {
                float t=(game.NowMs-shot.Fired)/(float)Math.Max(1,shot.Arrival-shot.Fired);
                float x=Mathf.Lerp(MapX(shot.Start.X),MapX(shot.Target.Position.X),t);
                float y=Mathf.Lerp(MapY(shot.Start.Y),MapY(shot.Target.Position.Y),t)-Mathf.Sin(Mathf.PI*t)*14;
                Box(x-6,y-2,12,4,Team(shot.Source.Side));
                Box(x-2,y-3,5,6,Text);
            }
            if (spell!=null && OnMap) Circle(World,spell.Radius,spell.Friendly?Mint:Red);
            if (cast!=null && game.NowMs-castTime<750)
            {
                Circle(effectAt,cast.Radius,cast.Friendly ? Mint : Red);
                Icon((int)cast.Kind,3,MapX(effectAt.X)-32,MapY(effectAt.Y)-32,64);
            }
        }
        GUI.matrix=before;
        Header();
        HandBar();
    }

    private void Tile(Cell cell)
    {
        float x=MapX(cell.Col-1),y=Top+(cell.Row-1)*Row;
        if (x+Col<0 || x>=1280) return;
        var hovering=OnMap && !dragging && HoverCell.Equals(cell);
        bool benefit=preview.TryGetValue(cell,out var names) && names.Count>0;
        bool partner=preview.TryGetValue(new Cell(cell.Row,cell.Col-1),out var left) && left.Contains("Cover");
        Color edge=benefit ? Gold : partner ? Mint : hovering ? Text : Fade(Mint,.22f);
        Box(x+4,y+3,Col-8,Row-6,Fade(hovering ? Mint : Ink,hovering?.28f:.18f));
        Box(x+4,y+3,Col-8,2,edge); Box(x+4,y+Row-5,Col-8,2,edge);
        Box(x+4,y+3,2,Row-6,edge); Box(x+Col-6,y+3,2,Row-6,edge);
        if (Player.Statues.TryGetValue(cell,out var tower)) DrawStatue(tower,x+Col/2,y+Row/2,benefit);
        else if (hovering && (moving!=null || selected!="")) Unit(moving?.UnitId ?? selected,x+52,y+8,54);
        if (benefit)
        {
            Box(x+8,y+8,46,names!.Count*18+3,Ink);
            for(int i=0;i<names.Count;i++)
                Center(x+8,y+9+18*i,46,18,names[i]=="Cover"?"掩护":names[i]=="Volley"?"齐射":"铁壁",13,Gold);
        }
    }

    private void DrawStatue(StatueState s,float x,float y,bool active)
    {
        if (x < -56 || x > 1336) return;
        bool enemy=s.Side==Side.Computer;
        Box(x-29,y+17,58,10,Ink);
        Box(x-25,y+14,50,5,active?Gold:Team(s.Side));
        GUI.color=new Color(.73f,.79f,.86f,.85f);
        Unit(s.UnitId,x-26,y-33,52,enemy);
        GUI.color=Color.white;
        if (s.EvolutionTier>0)
        {
            Box(x+29,y-18,31,24,Ink);
            Center(x+29,y-18,31,24,s.EvolutionRouteId![3]+s.EvolutionTier.ToString(),14,Gold,true);
        }
    }

    private void DrawSoldier(SoldierState s)
    {
        float x=MapX(s.Position.X),y=MapY(s.Position.Y);
        if (x < -45 || x>1325) return;
        var team=Team(s.Side);
        long time=game.NowMs;
        float lift=s.Definition.Flying ? 6+Mathf.Sin(time*.005f)*3 : 0;
        bool movingNow=s.LockedId==0 && s.MoveRate(time)>0;
        float hop=movingNow ? Mathf.Abs(Mathf.Sin(time*.009f+s.Id))*3 : 0;
        float thrust=s.LockedId!=0 && s.NextAttackMs-time>1000/s.Rate-135 ? (s.Side==Side.Player?5:-5) : 0;
        Box(x-17,y+16,34,6,Fade(Ink,.7f));
        Box(x-13,y+20,26,3,team);
        if (s.TotalShield>0)
        {
            GUI.color=Mint;
            GUI.DrawTexture(new Rect(x-27,y-28,54,54),circle);
            GUI.color=Color.white;
        }
        Unit(s.Definition.Id,x-23+thrust,y-25-lift-hop,46,s.Side==Side.Computer);
        Box(x-21,y-32,42,6,Ink);
        Box(x-20,y-31,40*(float)s.Health,4,team);
        if (s.Has(Modifier.Poison) || s.Has(Modifier.Slow) || s.Has(Modifier.Root))
            Box(x-21,y-37,42,3,s.Has(Modifier.Poison)?Mint:s.Has(Modifier.Root)?Gold:colors[0]);
        if (time-s.LastCastMs<800)
        {
            Box(x-41,y-56,82,20,Ink);
            Center(x-41,y-56,82,20,s.LastSkill,14,Gold);
        }
        if (options.ShowDamage && time-s.LastHitMs<410)
        {
            float v=y-22-(time-s.LastHitMs)*.053f;
            Center(x+10,v+1,55,25,"−"+s.LastDamage,16,Ink,true);
            Center(x+9,v,55,25,"−"+s.LastDamage,16,Text,true);
        }
    }

    private void Circle(Vec2 p,double radius,Color tint)
    {
        float rx=Col*(float)radius,ry=Row*(float)radius;
        GUI.color=tint;
        GUI.DrawTexture(new Rect(MapX(p.X)-rx,MapY(p.Y)-ry,2*rx,2*ry),circle);
        GUI.color=Color.white;
    }

    private void Header()
    {
        Box(0,0,1280,Top,Ink);
        Box(0,Top-2,1280,2,Border);
        foreach (var team in game.Sides.Values)
        {
            int x=team.Side==Side.Player ? 24 : 922;
            Write(x,14,226,31,$"{(team.Side==Side.Player?"我方":"敌方")}    {team.Hp} / 100",20,Team(team.Side),TextAnchor.MiddleLeft,true);
            Box(x,52,196,8,Border); Box(x,52,1.96f*team.Hp,8,Team(team.Side));
            Write(x,63,198,23,$"在场  {team.Soldiers.Count}    ·    石像  {team.Statues.Count}",14,Muted);
        }
        Frame(376,11,528,43,Panel,Border);
        Box(376+22*offset,12,176,41,Fade(Mint,.16f));
        for(int i=0;i<=3;i++) Box(376+i*176,12,1,41,Border);
        Box(376+22*offset,11,176,2,Mint); Box(376+22*offset,52,176,2,Mint);
        Box(442,13,2,39,Mint); Box(838,13,2,39,Red);
        foreach(var army in game.Sides.Values)
        foreach(var s in army.Soldiers.Values) Box(374+22*(float)s.Position.X,49-6*(float)s.Position.Y,5,5,Team(s.Side));
        if (Tap(376,11,528,43))
        {
            offset=Mathf.Clamp((mouse.x-376)/22-4,0,16);
            if (guideStep==2 && offset>=4) guideStep=3;
        }
        string phase=game.Wave==0?"准备布阵":$"第 {game.Wave} / 50 波";
        Center(368,56,544,34,$"{phase}    ·    {(game.Wave==50?"终局":"出兵")}  {game.UntilBoundary/1000d:0.0} 秒",19,Gold,true);
        if (Button(244,15,111,30,"返回家园",false,true,14)) offset=0;
        if (Button(244,50,111,30,"回合战报",false,game.Rounds.Count>0,14)) OpenReport();
        if (Button(1143,13,55,31,"设置",false,true,14)) OpenOptions();
        if (Button(1204,13,55,31,"暂停",false,true,14)) popup=Popup.Pause;
        if (Button(1143,50,116,31,$"速度  × {speed}",false,true,14)) speed=speed==1?2:speed==2?4:1;
    }
}
}
