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
        [NonSerialized] public Contact? contact;
        [NonSerialized] public Flight? flight;
        [NonSerialized] public Texture2D? sheet;

        public Texture2D Sheet => sheet ??= Load(id);
    }

    [Serializable]
    private sealed class Catalog
    {
        public Form[] units=null!;
        public Projectile link;
    }

    [Serializable]
    internal sealed class Contact
    {
        public string id="";
        public int impact,hold,n;
        public float radius;
        public Vector2[] points=null!;

        internal Vector2 Offset(int facing,int frame,Vector2 delta,float targetRadius,float aim,bool dense)
        {
            var tip=points[facing]*2;
            if (tip.x==0) return Vector2.zero;
            float weight=Mathf.SmoothStep(0,1,Mathf.InverseLerp(0,impact,frame))*
                Mathf.SmoothStep(1,0,Mathf.InverseLerp(impact+hold,n,frame));
            float sign=Mathf.Sign(tip.x);
            float x=sign*Mathf.Clamp((delta.x-tip.x)*sign-targetRadius*.68f,-8,dense?16:36);
            float goal=id.StartsWith("O2")?10:id.Contains("Bear")||id.StartsWith("O3")?6:aim;
            float limit=dense?12:16;
            return new Vector2(x,Mathf.Clamp(delta.y-goal+tip.y,-limit,limit))*weight;
        }
    }

    [Serializable]
    internal sealed class Flight
    {
        public string id="";
        public float[] @params=null!;

        internal Vector2 Sample(Vector2 start,Vector2 end,float t,out Vector2 direction)
        {
            var delta=end-start;
            float length=delta.magnitude;
            float u=t*(1-@params[3]+@params[3]*t);
            var bend=new Vector2(-delta.y,delta.x).normalized*(Mathf.Sign(delta.x)*@params[2]*Mathf.Min(2,length/100));
            bend.y-=Mathf.Min(2*@params[1],length*@params[0]/100);
            direction=id is "E4" or "E5" or "E7"?Vector2.right:delta+bend*(4-8*u);
            return Vector2.Lerp(start,end,u)+bend*(4*u*(1-u));
        }
    }

    [Serializable] private sealed class Contacts { public Contact[] list=null!; }
    [Serializable] private sealed class Flights { public Flight[] list=null!; }

    private readonly Dictionary<string,Form> forms=new();
    private readonly Texture2D portraits=Load("Portraits"), statues=Load("Statues"), shadows=Load("Shadows");
    private readonly Texture2D frame=Load("Frame"), ally=Load("AllyFill"), enemy=Load("EnemyFill");
    private readonly Texture2D projectiles=Load("Projectiles"), contactShadow=Load("Contact");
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
        foreach (var tip in JsonUtility.FromJson<Contacts>(Resources.Load<TextAsset>("ForgeMeleeTips").text).list)
        {
            string id=tip.id.Length>2 && tip.id[2]!='_'?tip.id.Insert(2,"-"):tip.id;
            forms[id].contact=tip;
        }
        foreach (var flight in JsonUtility.FromJson<Flights>(Resources.Load<TextAsset>("ForgeFlights").text).list)
        {
            forms[flight.id].flight=flight;
            forms[flight.id+"-A"].flight=flight;
            forms[flight.id+"-B"].flight=flight;
        }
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

    internal void DrawProjection(Form form,Clip clip,int frame,int facing,Vector2 foot,bool flying,bool dense)
    {
        float radius=(form.contact?.radius??10)*2.46f;
        GUI.color=new Color(.22f,.14f,.17f,flying?.08f:dense?.32f:.6f);
        GUI.DrawTexture(new Rect(foot.x-radius,foot.y+2-radius*.31f,2*radius,radius*.62f),contactShadow);
        var matrix=GUI.matrix;
        var projection=Matrix4x4.Translate(foot);
        projection.m01=.41f;
        projection.m11=.265f;
        GUI.matrix=matrix*projection;
        GUI.color=new Color(.14f,.1f,.12f,(dense?.14f:.255f)*(flying?.4f:1));
        var uv=clip.UV(form.Sheet,facing,frame);
        GUI.DrawTextureWithTexCoords(new Rect(-clip.x,clip.y-clip.height,clip.width,clip.height),
            form.Sheet,new Rect(uv.x,uv.yMax,uv.width,-uv.height));
        GUI.matrix=matrix;
        GUI.color=Color.white;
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
