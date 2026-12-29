#nullable enable
using System;
using System.Collections.Generic;
using UnityEngine;
using static ClashOfKingdoms.BattlefieldLayout;

namespace ClashOfKingdoms.Demo
{
internal sealed class BattleSounds
{
    [Serializable]
    private sealed class Cue { public string id=""; public bool major; }
    [Serializable]
    private sealed class Catalog { public Cue[] rows=null!; }

    private readonly Dictionary<string,AudioClip> clips=new();
    private readonly Dictionary<string,int> priorities=new();
    private readonly Dictionary<string,float> last=new();
    private readonly AudioSource[] voices=new AudioSource[10];
    private float lastMajor=-1;

    internal BattleSounds(GameObject camera)
    {
        if (!camera.TryGetComponent<AudioListener>(out _)) camera.AddComponent<AudioListener>();
        foreach (var clip in Resources.LoadAll<AudioClip>("ForgeAudio")) clips.Add(clip.name,clip);
        foreach (var cue in JsonUtility.FromJson<Catalog>(Resources.Load<TextAsset>("ForgeCues").text).rows)
        {
            priorities.Add(cue.id,cue.major?3:2);
        }
        for (int i=0;i<voices.Length;i++)
        {
            voices[i]=camera.AddComponent<AudioSource>();
            voices[i].playOnAwake=false;
        }
    }

    internal static string Impact(SoldierState source,SoldierState target) => source.Definition.Id switch
    {
        "H1" or "H2"=>"metal", "H3" or "E2"=>"spear", "E3" or "O2"=>"heavy",
        "E6" when source.BearForm=>"heavy", "O1" or "O7"=>"bite", "O3" or "E6"=>"slash",
        "O4" when source.Hits%4==0 || target.Definition.Flying=>"O4",
        "O5" when target.Health<=(target.Active("O5-A1",Modifier.Heal)?.6:.5)=>"O5",
        _=>"hit"
    };

    internal static string CueId(string id) => id switch
    {
        "H1-A2"=>"H2A2", "H4-B3"=>"H4B2", "H4-B2"=>"H4B1",
        _=>id.Replace("-","")
    };

    internal void Play(string id,float x)
    {
        if (x<0 || x>Width || AudioListener.volume<=0) return;
        id=CueId(id);
        priorities.TryGetValue(id,out int level);
        float now=Time.unscaledTime;
        if (level==3 && now-lastMajor<.4f) return;
        if (last.TryGetValue(id,out float previous) && now-previous<(level==3?.25f:level==2?.13f:.09f)) return;
        for (int i=level==3?9:level==2?7:4;i>=0;i--)
        {
            var voice=voices[i];
            if (voice.isPlaying) continue;
            voice.clip=clips[id];
            voice.panStereo=Mathf.Clamp((x/Width-.5f)*1.6f,-.72f,.72f);
            voice.volume=level==3?.39f:level==2?.235f:id=="hit"?.13f:.075f;
            voice.Play();
            last[id]=now;
            if (level==3) lastMajor=now;
            return;
        }
    }

    internal void Clear()
    {
        foreach (var voice in voices) voice.Stop();
        last.Clear();
        lastMajor=-1;
    }
}
}
