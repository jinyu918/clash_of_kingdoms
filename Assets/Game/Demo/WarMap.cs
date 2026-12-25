#nullable enable
using System;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;
using static ClashOfKingdoms.BattlefieldLayout;
using static ClashOfKingdoms.Demo.ForgeMap;

namespace ClashOfKingdoms.Demo
{
public sealed partial class KingdomsDemo
{
    private Vector2 origin;
    private float initialOffset;
    private bool dragging, down;
    private Cell? lastCell;
    private IReadOnlyDictionary<Cell,IReadOnlyList<string>> preview=null!;
    private float Scroll => Mathf.Round(offset*ScrollUnit/2)*2;
    private float MapX(double x) => X(x)-Scroll;
    private static float MapY(double y) => Y(y);
    private Vector2 MapPoint => new(mouse.x+Scroll,mouse.y);
    private Vec2 WorldPoint => World(MapPoint);
    private Cell? HoverCell => CellAt(Side.Player,MapPoint);
    private bool OnMap => Over(0,Top,Width,Bottom-Top);
    private readonly float[] portalAlpha={1,1};
    private Texture2D[] portals=null!, flags=null!;
    private Texture2D hoverTile=null!,overview=null!,viewFrame=null!,marker=null!,statueArt=null!;

    private void LoadMap()
    {
        Texture2D Art(string name) => Resources.Load<Texture2D>("Art/Forge/"+name);
        portals=new[]{Art("Portal0"),Art("Portal1")};
        flags=new[]{Art("Banner0"),Art("Banner1")};
        hoverTile=Art("Hover");
        overview=Art("Overview");
        viewFrame=Art("Viewport");
        marker=Art("UnitDot");
        statueArt=Art("Statue");
    }

    private void HandleMap(EventType type)
    {
        if (type==EventType.MouseDown)
        {
            down=OnMap;
            dragging=false;
            origin=mouse;
            initialOffset=offset;
        }
        if (down && type==EventType.MouseDrag)
        {
            if (Vector2.Distance(mouse,origin)>6) dragging=true;
            if (dragging) offset=Mathf.Clamp(initialOffset+(origin.x-mouse.x)/ScrollUnit,0,16);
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
            if (!game.CastSpell(Side.Player,spell.Kind,WorldPoint,out var reason)) { Notify(reason); return; }
            cast=spell;
            castTime=game.NowMs;
            effectAt=WorldPoint;
            Notify(spell.Name+" 已生效");
            ClearSelection();
            return;
        }
        var cell=HoverCell;
        if (moving!=null || selected!="")
        {
            if (!cell.HasValue)
            {
                Notify(Mathf.Abs(MapPoint.x-Gate)<Gap/2 ? "传送阵内不可建造，请选两侧石砖" : "请在蓝方阵地的石砖上布阵");
                return;
            }
            string message;
            bool success=moving!=null ? game.Move(Side.Player,moving.Id,cell.Value,out message)
                : game.Build(Side.Player,selected,cell.Value,out message);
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
        if (cell.HasValue && Player.Statues.TryGetValue(cell.Value,out var item))
        {
            statue=item;
            popup=Popup.Statue;
        }
    }

    private void UpdatePreview()
    {
        Cell? cell=OnMap && !dragging && (selected!="" || moving!=null) ? HoverCell : (Cell?)null;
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
        if (repaint)
        {
            var before=GUI.matrix;
            if (Time.unscaledTime<shakeUntil) GUI.matrix=before*Matrix4x4.Translate(new Vector3(Mathf.Sin(Time.unscaledTime*145)*4,0,0));
            DrawLandscape();
            if (offset<8)
                for (int row=1;row<=6;row++)
                for (int col=1;col<=8;col++) Tile(new Cell(row,col));
            if (offset>8)
                foreach (var tower in Enemy.Statues.Values)
                    DrawStatue(tower,CenterOf(tower.Side,tower.Cell),false);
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
            if (spell!=null && OnMap && CanTarget(WorldPoint))
                Circle(WorldPoint,spell.Radius,spell.Friendly?Mint:Red);
            if (cast!=null && game.NowMs-castTime<750)
            {
                Circle(effectAt,cast.Radius,cast.Friendly ? Mint : Red);
                Icon((int)cast.Kind,3,MapX(effectAt.X)-32,MapY(effectAt.Y)-32,64);
            }
            GUI.matrix=before;
        }
        Header();
        HandBar();
    }

    private Vector2 CenterOf(Side side,Cell cell) => ForgeMap.Center(side,cell)-new Vector2(Scroll,0);

    private void DrawLandscape()
    {
        GUI.DrawTextureWithTexCoords(new Rect(0,0,Width,Height),pass,new Rect(Scroll/Span,0,1f/3,1));
        int tick=(int)((game.NowMs+clock)*60/1000);
        for (int i=0;i<2;i++)
        {
            int gate=i==0 ? Gate : Span-Gate;
            if (gate-Scroll < -112 || gate-Scroll > Width+112) continue;
            float target=1;
            foreach (var army in game.Sides.Values)
            foreach (var u in army.Soldiers.Values)
            {
                float dx=X(u.Position.X)-gate;
                if (Mathf.Abs(dx)<130) target=Mathf.Min(target,Opacity(dx,Y(u.Position.Y)-360));
            }
            portalAlpha[i]=Mathf.MoveTowards(portalAlpha[i],target,4.5f*Time.unscaledDeltaTime);
            GUI.color=Fade(Color.white,portalAlpha[i]);
            Atlas(portals[i],tick%120,12,10,gate-Scroll-112,248,224,224);
            GUI.color=Color.white;
            float x=(i==0 ? 138 : Span-138)-Scroll-80;
            Atlas(flags[i],(tick+i*24)%60,10,6,x,4,160,80);
            Atlas(flags[i],(tick+i*24+12)%60,10,6,x,482,160,80);
        }
    }

    private static void Atlas(Texture2D atlas,int frame,int cols,int rows,float x,float y,float width,float height)
    {
        if (x+width<=0 || x>=Width) return;
        GUI.DrawTextureWithTexCoords(new Rect(x,y,width,height),atlas,
            new Rect((frame%cols)/(float)cols,1-(frame/cols+1)/(float)rows,1f/cols,1f/rows));
    }

    private void Tile(Cell cell)
    {
        var center=CenterOf(Side.Player,cell);
        float x=center.x-Col/2,y=center.y-Row/2;
        if (x+Col<0 || x>=Width) return;
        bool hovering=OnMap && !dragging && HoverCell.Equals(cell);
        bool benefit=preview.TryGetValue(cell,out var names) && names.Count>0;
        bool partner=preview.TryGetValue(new Cell(cell.Row,cell.Col-1),out var left) && left.Contains("Cover");
        if (hovering || benefit || partner)
        {
            GUI.color=hovering?Color.white:benefit?Gold:Mint;
            GUI.DrawTexture(new Rect(x,y,Col,Row),hoverTile);
            GUI.color=Color.white;
        }
        if (Player.Statues.TryGetValue(cell,out var tower)) DrawStatue(tower,center,benefit);
        else if (hovering && (moving!=null || selected!=""))
        {
            GUI.color=Fade(Color.white,.8f);
            Unit(moving?.UnitId ?? selected,x+20,y+4,56);
            GUI.color=Color.white;
        }
        if (benefit)
        {
            int count=names!.Count;
            Box(x+3,y+Row-21,38*count,19,Ink);
            for(int i=0;i<count;i++)
                Center(x+3+i*38,y+Row-21,38,19,names[i]=="Cover"?"掩护":names[i]=="Volley"?"齐射":"铁壁",13,Gold);
        }
    }

    private void DrawStatue(StatueState s,Vector2 center,bool active)
    {
        float x=center.x,y=center.y;
        if (x < -56 || x > Width+56) return;
        GUI.DrawTextureWithTexCoords(new Rect(x-40,y+5,80,24),statueArt,new Rect(0,0,1,12f/42));
        GUI.color=new Color(.85f,.86f,.82f,1);
        Unit(s.UnitId,x-28,y-41,56,s.Side==Side.Computer);
        GUI.color=Color.white;
        Box(x-11,y+15,22,4,active?Gold:Team(s.Side));
        if (s.EvolutionTier>0)
        {
            Box(x+10,y-34,32,20,Ink);
            Center(x+10,y-34,32,20,s.EvolutionRouteId![3]+s.EvolutionTier.ToString(),13,Gold,true);
        }
    }

    private void DrawSoldier(SoldierState s)
    {
        float x=MapX(s.Position.X),y=MapY(s.Position.Y);
        if (x < -45 || x>1325) return;
        var team=Team(s.Side);
        long time=game.NowMs;
        float lift=s.Definition.Flying ? 6+Mathf.Sin(time*.005f)*3 : 0;
        float hop=s.Moving ? Mathf.Abs(Mathf.Sin(time*.009f+s.Id))*3 : 0;
        bool left=s.Side==Side.Computer;
        var opponents=left?Player:Enemy;
        if (s.LockedId!=0 && opponents.Soldiers.TryGetValue(s.LockedId,out var target))
            left=target.Position.X<s.Position.X;
        float thrust=time-s.LastAttackMs<135 ? (left?-5:5) : 0;
        Box(x-17,y+16,34,6,Fade(Ink,.7f));
        Box(x-13,y+20,26,3,team);
        if (s.TotalShield>0)
        {
            GUI.color=Mint;
            GUI.DrawTexture(new Rect(x-27,y-28,54,54),circle);
            GUI.color=Color.white;
        }
        Unit(s.Definition.Id,x-23+thrust,y-25-lift-hop,46,left);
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

    private void Circle(Vec2 p,double radius,Color tint) => DrawRange(circle,p,radius,Scroll,tint);

    private void MiniMap()
    {
        if (repaint)
        {
            GUI.DrawTexture(new Rect(436,8,408,68),overview);
            foreach (var army in game.Sides.Values)
            {
                GUI.color=Team(army.Side);
                foreach (var soldier in army.Soldiers.Values)
                {
                    var dot=Marker(soldier.Position);
                    GUI.DrawTexture(new Rect(dot.x-2,dot.y-2,4,4),marker);
                }
            }
            GUI.color=Color.white;
            GUI.DrawTexture(new Rect(MiniX(Scroll),MiniTop,MiniWidth,MiniHeight),viewFrame);
        }
        if (Tap(436,8,408,68))
        {
            offset=Mathf.Clamp((mouse.x-MiniLeft-MiniWidth/2)/MiniUnit,0,16);
            if (guideStep==2 && offset>=4) guideStep=3;
        }
    }
}
}
