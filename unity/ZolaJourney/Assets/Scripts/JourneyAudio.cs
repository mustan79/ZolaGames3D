using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace ZolaJourney
{
    public sealed class JourneyAudio : MonoBehaviour
    {
        JourneyClient client;
        AudioSource music, ambience, narrator, footsteps, spatial;
        JObject manifest;
        readonly Queue<string> speech = new Queue<string>();
        readonly HashSet<string> heard = new HashSet<string>();
        string track, pendingPrompt;
        Coroutine story;
        public bool StoryPlaying { get; private set; }
        public float MusicVolume = .14f;
        public float AmbienceVolume = .30f;
        void Start()
        {
            client=GetComponent<JourneyClient>();manifest=JObject.Parse(Resources.Load<TextAsset>("Data/audio-manifest").text);
            music=Source("Music",true);ambience=Source("Biome ambience",true);narrator=Source("Narrator",false);footsteps=Source("Footsteps",false);
            var samples=new float[6000];var rng=new System.Random(91);for(int i=0;i<samples.Length;i++){float t=i/(float)samples.Length;samples[i]=((float)rng.NextDouble()*2-1)*Mathf.Exp(-t*12)*.12f;}
            var step=AudioClip.Create("Synthesized gravel footstep",samples.Length,1,48000,false);step.SetData(samples,0);footsteps.clip=step;
            var river=new GameObject("Positional river");spatial=river.AddComponent<AudioSource>();spatial.spatialBlend=1;spatial.rolloffMode=AudioRolloffMode.Linear;spatial.minDistance=2;spatial.maxDistance=40;spatial.loop=true;spatial.volume=.15f;
            client.StateChanged+=Sync;
        }
        AudioSource Source(string name,bool loop){var go=new GameObject(name);go.transform.SetParent(transform);var source=go.AddComponent<AudioSource>();source.loop=loop;source.playOnAwake=false;return source;}
        AudioClip Clip(string path)=>Resources.Load<AudioClip>("Audio/"+Path.GetFileNameWithoutExtension(path));
        void Play(AudioSource source,string path){var clip=Clip(path);if(clip==null){Debug.LogWarning("Ses bulunamadı: "+path);return;}source.clip=clip;source.Play();}
        void Sync()
        {
            var me=client.Me;
            if(me==null){heard.Clear();track=null;SkipStory();music.Stop();ambience.Stop();spatial.Stop();speech.Clear();return;}
            if(!client.Playing){if((bool?)client.State?["started"]==false){heard.Clear();track=null;}return;}
            string next=(string)me["track"];
            if(next!=track)
            {
                track=next;SkipStory();var entry=manifest["tracks"][track];Play(music,(string)entry["music"]);Play(ambience,(string)entry["ambience"]);
                if(track!="Dağ Yolu"){spatial.transform.position=new Vector3(23,0,(float)me["distance"]+8);Play(spatial,(string)entry["ambience"]);}else spatial.Stop();
                if(!heard.Contains(track)){heard.Add(track);story=StartCoroutine(Story((string)entry["narration"]));}
            }
            var pending=me["pending"] as JObject;string prompt=(string)pending?["prompt"];
            if(prompt!=null&&prompt!=pendingPrompt){pendingPrompt=prompt;ReadQuestion();}
        }
        IEnumerator Story(string path)
        {
            StoryPlaying=true;client.Send("pause","value",true);speech.Clear();Play(narrator,path);
            while(narrator.isPlaying)yield return null;
            StoryPlaying=false;story=null;if(client.Playing)client.Send("pause","value",false);
        }
        public void SkipStory(){if(story!=null){StopCoroutine(story);story=null;}if(StoryPlaying){StoryPlaying=false;narrator.Stop();if(client!=null&&client.Playing)client.Send("pause","value",false);}}
        public void ReplayStory(){if(track==null)return;SkipStory();story=StartCoroutine(Story((string)manifest["tracks"][track]["narration"]));}
        public void ReadEnvironment(){if(track!=null)Enqueue("clip-environment-"+Slug(track));}
        static string Slug(string name)=>name=="Ana Parkur"?"main":name=="Dağ Yolu"?"mountain":name=="Orman Yolu"?"forest":name=="Tarla Yolu"?"field":"village";
        public void ReadStatus()
        {
            var me=client.Me;if(me==null)return;
            Enqueue("clip-status-track-"+Slug((string)me["track"]));Enqueue("clip-square-"+me["square"]);Enqueue("clip-status-score-"+me["score"]);Enqueue("clip-status-stars-"+Mathf.Clamp((int)me["stars"],0,40));
        }
        public void ReadQuestion()
        {
            string prompt=(string)client.Me?["pending"]?["prompt"];if(prompt==null)return;
            // The imported manifest maps the original local questions to their recorded clips.
            var recorded=manifest["questionAudio"] as JObject;
            if(recorded?[prompt]!=null){Enqueue(Path.GetFileNameWithoutExtension((string)recorded[prompt]));return;}
            var clips=manifest["clips"] as JObject;
            if(clips!=null)
            {
                foreach(var entry in clips.Properties())
                {
                    if(entry.Value is JObject obj && ((string)obj["text"]==prompt || ((string)obj["text"])?.Contains(prompt)==true)) { Enqueue(Path.GetFileNameWithoutExtension((string)obj["file"]??entry.Name));return; }
                }
            }
            Debug.LogWarning("Soru için kayıtlı anlatım bulunamadı: "+prompt);
        }
        void Enqueue(string name){speech.Enqueue(name);}
        void Update()
        {
            if(music==null)return;music.volume=MusicVolume*(narrator.isPlaying ? .25f : 1f);ambience.volume=AmbienceVolume;
            if(!StoryPlaying&&!narrator.isPlaying&&speech.Count>0)Play(narrator,speech.Dequeue());
            var me=client.Me;bool walking=client.Playing&&me!=null&&!(bool)me["paused"]&&me["pending"].Type==JTokenType.Null&&(Input.GetKey(KeyCode.W)||Input.GetKey(KeyCode.S)||client.MobileForward!=0);
            if(walking&&!footsteps.isPlaying&&Time.unscaledTime>=nextStep){footsteps.Play();nextStep=Time.unscaledTime+((client.MobileRun||Input.GetKey(KeyCode.LeftShift)) ? .29f : .46f);}
        }
        float nextStep;
    }
}
