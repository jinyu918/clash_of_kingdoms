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
    private readonly HashSet<string> major=new();
    private readonly AudioSource[] voices=new AudioSource[5];
    private readonly AudioSource music,notice,formation;
    private UserSettings settings=UserSettings.Default;
    private int wave,remaining=4;
    private bool crowded,paused;
    private float lastLaunch=-10,lastImpact=-10,accentAt,lastMajor=-10,formationAt;

    internal BattleSounds(GameObject camera)
    {
        foreach (var clip in Resources.LoadAll<AudioClip>("ForgeAudio")) clips.Add(clip.name,clip);
        foreach (var clip in Resources.LoadAll<AudioClip>("ForgeMix")) clips.Add(clip.name,clip);
        foreach (var cue in JsonUtility.FromJson<Catalog>(Resources.Load<TextAsset>("ForgeCues").text).rows)
            if (cue.major) major.Add(cue.id);

        AudioSource Source()
        {
            var source=camera.AddComponent<AudioSource>();
            source.playOnAwake=false;
            return source;
        }
        for (int i=0;i<voices.Length;i++) voices[i]=Source();
        music=Source();
        music.clip=clips["Meadow"];
        music.loop=true;
        notice=Source();
        formation=Source();
    }

    internal void Configure(UserSettings options) => settings=options;

    internal void Pause()
    {
        if (paused) return;
        paused=true;
        music.Pause();
        StopEffects();
    }

    private void StopEffects()
    {
        notice.Stop();
        formation.Stop();
        foreach (var voice in voices) voice.Stop();
    }

    internal void Clear()
    {
        StopEffects();
        music.Stop();
        music.volume=0;
        paused=crowded=false;
        wave=0;
        remaining=4;
        ResetIntervals();
    }

    private void ResetIntervals()
    {
        accentAt=formationAt=0;
        lastLaunch=lastImpact=lastMajor=-10;
    }

    internal string? SetClock(int currentWave,long milliseconds)
    {
        if (currentWave!=wave)
        {
            wave=currentWave;
            remaining=4;
            ResetIntervals();
            return "Wave";
        }
        int seconds=(int)Math.Min(4,(milliseconds+999)/1000);
        if (seconds<=0 || seconds>=remaining) return null;
        remaining=seconds;
        return "Tick";
    }

    internal void Resume()
    {
        if (!paused) return;
        paused=false;
        music.UnPause();
    }

    internal void Update(GameController game)
    {
        crowded=game.GetSide(Side.Player).Soldiers.Count+game.GetSide(Side.Computer).Soldiers.Count>8;
        var cue=SetClock(game.Wave,game.UntilBoundary);
        if (cue!=null && settings.NoticeVolume>0)
        {
            notice.clip=clips[cue];
            notice.volume=.135f*(cue=="Wave"?1:.74f)*settings.NoticeVolume/100;
            notice.Play();
        }
        float target=.045f*settings.MusicVolume/100*(remaining<=3?.52f:1);
        music.volume=target==0?0:Mathf.MoveTowards(music.volume,target,Time.unscaledDeltaTime*.65f);
        if (target==0)
        {
            if (music.isPlaying) music.Pause();
        }
        else if (!music.isPlaying)
        {
            music.UnPause();
            if (!music.isPlaying) music.Play();
        }
    }

    internal void Formation(bool upgraded)
    {
        if (paused || Time.unscaledTime<formationAt || settings.BattleVolume==0 || AudioListener.volume<=0) return;
        formationAt=Time.unscaledTime+.32f;
        formation.clip=clips[upgraded?"promote":"deploy"];
        formation.volume=.165f*settings.BattleVolume/100;
        formation.Play();
    }

    internal static string CueId(string id) => id switch
    {
        "H1-A2"=>"H2A2", "H4-B3"=>"H4B2", "H4-B2"=>"H4B1",
        _=>id.Replace("-","")
    };

    internal void Launch(string id,float x)
    {
        float now=Time.unscaledTime;
        if (now-lastLaunch<(crowded?3.1f:.16f) || now-lastMajor<.3f) return;
        string sound=id switch { "H5"=>"fire", "H6"=>"gun", "H7"=>"lightning",
            "H4" or "E1" or "O4" or "O5"=>"volley", _=>"magic" };
        if (Play(sound,x,crowded?.12f:.24f)) lastLaunch=now;
    }

    internal void Impact(SoldierState source,float x)
    {
        float now=Time.unscaledTime;
        if (now-lastImpact<(crowded?.86f:.083f) || now-lastMajor<.3f) return;
        var (id,gain)=source.Definition.Id switch
        {
            "E3" or "O2"=>("clash0",.46f),
            "E6" when source.BearForm=>("clash0",.46f),
            "O1" or "O7"=>("clash1",.32f),
            _ when source.Definition.Range==RangeClass.Melee=>("clash2",.36f),
            _=>("hit",.19f)
        };
        if (Play(id,x,gain)) lastImpact=now;
    }

    internal void Skill(string id,float x)
    {
        id=CueId(id);
        float now=Time.unscaledTime;
        if (major.Contains(id))
        {
            if (now-lastMajor>=2.6f && Play(id,x,.33f)) lastMajor=now;
            return;
        }
        if (now<accentAt || now-lastMajor<.3f || now-lastImpact<.2f) return;
        if (id is "H3" or "H7" or "E3" or "E6" or "O2" or "E2A2" or "E3A1" or "H5B1" or "O1B3")
            if (Play(id,x,.21f)) accentAt=now+2.8f;
    }

    private bool Play(string id,float x,float gain)
    {
        if (paused || x<0 || x>Width || AudioListener.volume<=0 || settings.BattleVolume==0) return false;
        foreach (var voice in voices)
        {
            if (voice.isPlaying) continue;
            voice.clip=clips[id];
            voice.panStereo=Mathf.Clamp((x/Width-.5f)*1.6f,-.72f,.72f)*.32f;
            voice.volume=.5f*gain*settings.BattleVolume/100*(crowded?.12f:1)*(remaining<=3?.55f:1);
            voice.Play();
            return true;
        }
        return false;
    }
}
}
