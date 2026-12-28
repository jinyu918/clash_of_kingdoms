#nullable enable
using System;
using System.Collections.Generic;
using UnityEngine;

namespace ClashOfKingdoms.Demo
{
internal sealed class ForgeFx
{
    [Serializable]
    internal sealed class Clip
    {
        public string key="";
        public int n,w,h,cols,px,py;
        public bool ground,important,loop;
        [NonSerialized] public Texture2D? sheet;
        public Rect UV(int frame)
        {
            int rows=(n+cols-1)/cols;
            return new Rect(frame%cols/(float)cols,1-(frame/cols+1)/(float)rows,1f/cols,1f/rows);
        }
    }

    [Serializable]
    internal sealed class Cue
    {
        public string key="",from="",to="";
        public int at,n,x,y,dy,arc,span;
    }

    [Serializable]
    private sealed class Skill
    {
        public string id="";
        public Cue[] events=null!;
    }

    [Serializable]
    private sealed class Catalog
    {
        public int fps;
        public Clip[] clips=null!;
        public Skill[] skills=null!;
    }

    [Serializable]
    internal sealed class Socket
    {
        public string key="";
        public int[] chest=null!,eyes=null!,tips=null!;
    }

    [Serializable]
    private sealed class Wolf { public Socket[] entries=null!; }

    private readonly Dictionary<string,Clip> clips=new();
    private readonly Dictionary<(string,int,int),Socket> sockets=new();
    private readonly Dictionary<string,Cue[]> routes=new();
    internal IReadOnlyList<Cue> Route(string id)=>routes[id];
    private readonly int fps;
    internal IEnumerable<Clip> Clips=>clips.Values;
    internal Clip this[string key]=>clips[key];
    internal Socket Pose(string action,int facing,int frame)=>sockets[(action,facing,frame)];

    internal ForgeFx()
    {
        var catalog=JsonUtility.FromJson<Catalog>(Resources.Load<TextAsset>("ForgeFX/catalog").text);
        fps=catalog.fps;
        foreach (var clip in catalog.clips) clips.Add(clip.key,clip);
        var evolution=JsonUtility.FromJson<Catalog>(Resources.Load<TextAsset>("ForgeFX/Evolutions").text);
        foreach (var clip in evolution.clips) clips.Add(clip.key,clip);
        foreach (var skill in evolution.skills) routes.Add(skill.id,skill.events);
        foreach (var socket in JsonUtility.FromJson<Wolf>(Resources.Load<TextAsset>("ForgeFX/wolf").text).entries)
        {
            var parts=socket.key.Split('_');
            sockets.Add((parts[1],int.Parse(parts[2]),int.Parse(parts[3])),socket);
        }
    }

    internal int Duration(string key)=>(clips[key].n*1000+fps-1)/fps;

    internal void Draw(string key,Vector2 point,long age,float angle=0,float alpha=1,float scaleX=1,float scaleY=1)
    {
        if (age<0) return;
        var c=clips[key];
        int frame=(int)(age*fps/1000);
        frame=c.loop?frame%c.n:Math.Min(c.n-1,frame);
        var sheet=c.sheet ??= Resources.Load<Texture2D>("ForgeFX/"+key);
        var matrix=GUI.matrix;
        var color=GUI.color;
        GUI.color=new Color(1,1,1,alpha);
        GUI.matrix=matrix*Matrix4x4.TRS(new Vector3(Mathf.Round(point.x),Mathf.Round(point.y),0),
            Quaternion.Euler(0,0,angle),new Vector3(scaleX,scaleY,1));
        GUI.DrawTextureWithTexCoords(new Rect(-c.px,-c.py,c.w,c.h),sheet,c.UV(frame));
        GUI.matrix=matrix;
        GUI.color=color;
    }

    internal void Beam(string key,Vector2 from,Vector2 to,long age)
    {
        var delta=to-from;
        Draw(key,(from+to)*.5f,age,Mathf.Atan2(delta.y,delta.x)*Mathf.Rad2Deg,.82f,delta.magnitude/(clips[key].w-16));
    }
}
}
