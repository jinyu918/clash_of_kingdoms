#nullable enable
using System;
using System.Collections.Generic;
using UnityEngine;

namespace ClashOfKingdoms.Demo
{
internal sealed class ForgeUnits
{
    [Serializable]
    internal struct Clip
    {
        public int top, width, height, x, y, frames;

        public Rect UV(Texture2D sheet,int facing,int frame)
        {
            int columns=sheet.width/width;
            int index=facing*frames+frame;
            return Region(sheet,index%columns*width,top+index/columns*height,width,height);
        }
    }

    [Serializable]
    internal struct Projectile
    {
        public int top, width, height, frames;
        public bool evolved;
        public Vector2 pivot;
        public Vector2[] offsets;
    }

    [Serializable]
    internal sealed class Form
    {
        public string id="";
        public int index, bar, height, aim, impact, portraitSize;
        public Clip idle, move, ready, attack, transform, death;
        public Projectile shot;
        [NonSerialized] public Texture2D? sheet;

        public Texture2D Sheet => sheet ??= Load(id);
    }

    [Serializable]
    private sealed class Catalog
    {
        public Form[] units=null!;
        public Projectile link;
    }

    private readonly Dictionary<string,Form> forms=new();
    private readonly Texture2D portraits=Load("Portraits"), statues=Load("Statues"), shadows=Load("Shadows");
    private readonly Texture2D frame=Load("Frame"), ally=Load("AllyFill"), enemy=Load("EnemyFill");
    private readonly Texture2D projectiles=Load("Projectiles");
    private readonly Texture2D evolvedStatues=Load("EvolvedStatues"), evolvedShots=Load("EvolvedShots");
    private readonly Texture2D evolvedShadows=Load("EvolvedShadows");
    internal readonly Projectile Link;

    private static Texture2D Load(string name) => Resources.Load<Texture2D>("Art/Units/"+name);
    internal ForgeUnits()
    {
        var catalog=JsonUtility.FromJson<Catalog>(Resources.Load<TextAsset>("Art/Units/Clips").text);
        foreach (var form in catalog.units) forms.Add(form.id,form);
        Link=catalog.link;
        var evolved=JsonUtility.FromJson<Catalog>(Resources.Load<TextAsset>("Art/Units/Evolutions").text);
        foreach (var form in evolved.units) forms.Add(form.id,form);
    }

    internal Form this[string id] => forms[id];
    private Form Body(SoldierState s) => forms[s.King!=null?"Guard":s.Route?.Id ?? s.Definition.Id];

    internal Form For(SoldierState s) => s.BearForm
        ? forms[s.Route?.Id switch { "E6-A"=>"E6-A_Bear", "E6-B"=>"E6-B_Bear", _=>"E6_Bear" }]
        : Body(s);

    internal Form DisplayForm(SoldierState s,long time) =>
        s.BearForm && (time-s.TransformedAt)*30<Body(s).transform.frames*1000 ? Body(s) : For(s);

    internal void ReleaseSheets()
    {
        foreach (var form in forms.Values)
        {
            if (form.sheet==null) continue;
            Resources.UnloadAsset(form.sheet);
            form.sheet=null;
        }
    }

    private static Rect Region(Texture2D sheet,int x,int y,int width,int height) =>
        new(x/(float)sheet.width,1-(y+height)/(float)sheet.height,width/(float)sheet.width,height/(float)sheet.height);

    internal void DrawPortrait(string id,Rect rect)
    {
        var form=forms[id];
        int side=form.portraitSize, pad=(100-side)/2;
        GUI.DrawTextureWithTexCoords(rect,portraits,
            Region(portraits,form.index%7*100+pad,form.index/7*100+pad,side,side));
    }

    internal Rect DrawStatue(string id,Side side,Vector2 center)
    {
        if (id.Length>2)
        {
            int tile=forms[id].index+(side==Side.Computer?42:0);
            var rect=new Rect(center.x-56,center.y-88,112,128);
            GUI.DrawTextureWithTexCoords(rect,evolvedStatues,Region(evolvedStatues,tile%7*112,tile/7*128,112,128));
            return rect;
        }
        int index=forms[id].index+(side==Side.Computer?21:0);
        var bounds=new Rect(center.x-48,center.y-80,96,108);
        GUI.DrawTextureWithTexCoords(bounds,statues,
            Region(statues,index%7*96,index/7*108,96,108));
        return bounds;
    }

    internal void DrawShadow(Form form,Vector2 foot)
    {
        var sheet=form.id.Length==2 || form.id=="E6_Bear"?shadows:evolvedShadows;
        GUI.DrawTextureWithTexCoords(new Rect(foot.x-40,foot.y-14,80,28),sheet,
            Region(sheet,form.index%7*80,form.index/7*28,80,28));
    }

    internal void DrawHealth(SoldierState s,Rect bar)
    {
        GUI.DrawTexture(bar,frame);
        GUI.DrawTexture(new Rect(bar.x+1,bar.y+1,Mathf.Ceil((bar.width-2)*(float)s.Health),bar.height-2),
            s.Side==Side.Player?ally:enemy);
    }

    internal void DrawProjectile(Projectile shot,int tick,Vector2 point,Vector2 direction,bool beam)
    {
        var sheet=shot.evolved?evolvedShots:projectiles;
        float scale=beam?direction.magnitude/(shot.width-16):1;
        var before=GUI.matrix;
        float angle=Mathf.Atan2(direction.y,direction.x)*Mathf.Rad2Deg;
        GUI.matrix=before*Matrix4x4.TRS(point,Quaternion.Euler(0,0,angle),Vector3.one);
        GUI.DrawTextureWithTexCoords(new Rect(-shot.pivot.x*scale,-shot.pivot.y,shot.width*scale,shot.height),
            sheet,Region(sheet,tick%shot.frames*shot.width,shot.top,shot.width,shot.height));
        GUI.matrix=before;
    }
}
}
