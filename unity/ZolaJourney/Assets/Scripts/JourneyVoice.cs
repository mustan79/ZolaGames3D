using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.Networking;
using Unity.WebRTC;

namespace ZolaJourney
{
    public sealed class JourneyVoice : MonoBehaviour
    {
        sealed class Peer
        {
            public RTCPeerConnection Connection;
            public AudioSource Audio;
            public AudioStreamTrack Received;
            public readonly Queue<RTCIceCandidateInit> Candidates=new Queue<RTCIceCandidateInit>();
            public bool HasRemote;
        }
        JourneyClient client;
        AudioSource microphone;
        AudioStreamTrack localTrack;
        MediaStream stream;
        RTCConfiguration config;
        readonly Dictionary<string,Peer> peers=new Dictionary<string,Peer>();
        bool enabledMic,opening;
        string device;
        Coroutine rtcUpdate;
        Coroutine fixture;
        public bool MicrophoneEnabled=>enabledMic;
        public int PeerCount=>peers.Count;
        public int ConnectedPeers=>peers.Values.Count(p=>p.Connection.ConnectionState==RTCPeerConnectionState.Connected);
        void Start()
        {
            client=GetComponent<JourneyClient>();client.Message+=OnMessage;client.StateChanged+=Reconcile;
            rtcUpdate=StartCoroutine(WebRTC.Update());
        }
        void Update(){if(Input.GetKeyDown(KeyCode.M)&&!GetComponent<JourneyUI>().Typing)ToggleMicrophone();}
        public void ToggleMicrophone(){if(enabledMic||opening)DisableMicrophone();else StartCoroutine(Enable());}
        public IEnumerator EnableTestTone(float frequency)
        {
            DisableMicrophone();
            using(var request=UnityWebRequest.Get(client.ServerUrl.TrimEnd('/')+"/api/rtc"))
            {
                request.timeout=10;yield return request.SendWebRequest();
                if(request.result!=UnityWebRequest.Result.Success)throw new InvalidOperationException("RTC fixture configuration unavailable.");
                var servers=new List<RTCIceServer>();
                foreach(JObject s in (JArray)JObject.Parse(request.downloadHandler.text)["iceServers"])
                    servers.Add(new RTCIceServer{urls=s["urls"] is JArray a?a.Select(v=>(string)v).ToArray():new[]{(string)s["urls"]},username=(string)s["username"],credential=(string)s["credential"]});
                config=new RTCConfiguration{iceServers=servers.ToArray()};
            }
            localTrack=new AudioStreamTrack();stream=new MediaStream();stream.AddTrack(localTrack);enabledMic=true;
            client.Send("mic","value",true);fixture=StartCoroutine(FeedTone(frequency));Reconcile();
        }
        IEnumerator FeedTone(float frequency)
        {
            var samples=new float[960];double phase=0;
            while(enabledMic&&localTrack!=null)
            {
                for(int i=0;i<samples.Length;i++){samples[i]=(float)Math.Sin(phase)*.08f;phase+=2*Math.PI*frequency/48000;}
                localTrack.SetData(samples,1,48000);yield return new WaitForSecondsRealtime(.02f);
            }
        }
        public IEnumerator ReadInbound(Action<ulong,double> complete)
        {
            ulong bytes=0;double energy=0;
            foreach(var peer in peers.Values.ToArray())
            {
                if(peer.Connection.ConnectionState!=RTCPeerConnectionState.Connected)continue;
                var op=peer.Connection.GetStats();yield return op;if(op.IsError)continue;
                using(var report=op.Value)foreach(var stat in report.Stats.Values)if(stat is RTCInboundRTPStreamStats audio){bytes+=audio.bytesReceived;energy+=audio.totalAudioEnergy;}
            }
            complete(bytes,energy);
        }
        IEnumerator Enable()
        {
            if(opening)yield break;opening=true;
            yield return Application.RequestUserAuthorization(UserAuthorization.Microphone);
            if(!opening)yield break;
            if(!Application.HasUserAuthorization(UserAuthorization.Microphone)){client.Status="Mikrofon izni verilmedi.";opening=false;yield break;}
            if(Microphone.devices.Length==0){client.Status="Mikrofon bulunamadı.";opening=false;yield break;}
            using(var request=UnityWebRequest.Get(client.ServerUrl.TrimEnd('/')+"/api/rtc"))
            {
                request.timeout=10;yield return request.SendWebRequest();if(!opening)yield break;
                if(request.result!=UnityWebRequest.Result.Success){client.Status="Ses bağlantı ayarları alınamadı.";opening=false;yield break;}
                var rtc=JObject.Parse(request.downloadHandler.text);var servers=new List<RTCIceServer>();
                foreach(JObject s in (JArray)rtc["iceServers"])
                {
                    string[] urls=s["urls"] is JArray a?a.Select(v=>(string)v).ToArray():new[]{(string)s["urls"]};
                    servers.Add(new RTCIceServer{urls=urls,username=(string)s["username"],credential=(string)s["credential"]});
                }
                config=new RTCConfiguration{iceServers=servers.ToArray()};
            }
            device=Microphone.devices[0];
            microphone=new GameObject("Local microphone").AddComponent<AudioSource>();microphone.loop=true;microphone.playOnAwake=false;
            microphone.clip=Microphone.Start(device,true,1,48000);
            float deadline=Time.realtimeSinceStartup+5;
            while(opening&&Microphone.GetPosition(device)<=0&&Time.realtimeSinceStartup<deadline)yield return null;
            if(!opening)yield break;
            if(Microphone.GetPosition(device)<=0){DisableMicrophone();client.Status="Mikrofon başlatılamadı.";yield break;}
            microphone.Play();localTrack=new AudioStreamTrack(microphone){Loopback=false};stream=new MediaStream();stream.AddTrack(localTrack);
            enabledMic=true;opening=false;client.Send("mic","value",true);client.Status="Mikrofon açık · 14 metre içinde sohbet";Reconcile();
        }
        bool Eligible(string id)
        {
            var me=client.Me;if(!enabledMic||!client.Playing||me==null)return false;
            foreach(JObject p in (JArray)client.State["players"])
                if((string)p["id"]==id)return (bool)p["mic"]&&(string)p["track"]==(string)me["track"]&&Math.Abs((float)p["distance"]-(float)me["distance"])<=14;
            return false;
        }
        Peer Create(string id)
        {
            if(peers.TryGetValue(id,out var old))return old;
            var pc=new RTCPeerConnection(ref config);var peer=new Peer{Connection=pc,Audio=new GameObject("Voice "+id).AddComponent<AudioSource>()};peer.Audio.loop=true;peer.Audio.playOnAwake=false;peers[id]=peer;
            pc.AddTrack(localTrack,stream);
            pc.OnIceCandidate=c=>{if(c!=null&&Eligible(id))client.Send("signal","to",id,"payload",new JObject{["candidate"]=new JObject{["candidate"]=c.Candidate,["sdpMid"]=c.SdpMid,["sdpMLineIndex"]=c.SdpMLineIndex}});};
            pc.OnTrack=e=>{if(e.Track is AudioStreamTrack audio){peer.Received=audio;peer.Audio.SetTrack(audio);peer.Audio.Play();}};
            pc.OnConnectionStateChange=s=>{if(s==RTCPeerConnectionState.Connected)client.Status="Canlı sohbet açık";if(s==RTCPeerConnectionState.Failed){client.Status="Ses bağlantısı başarısız; TURN gerekebilir.";Close(id);}};
            return peer;
        }
        void Reconcile()
        {
            if(client.Me==null){DisableMicrophone();return;}
            foreach(var id in peers.Keys.ToArray())if(!Eligible(id))Close(id);
            if(!enabledMic||!client.Playing)return;
            foreach(JObject p in (JArray)client.State["players"])
            {
                string id=(string)p["id"];if(id==client.PlayerId||!Eligible(id))continue;
                if(peers.TryGetValue(id,out var peer)){peer.Audio.volume=Mathf.Max(.15f,1-Mathf.Abs((float)p["distance"]-(float)client.Me["distance"])/16);continue;}
                if(string.CompareOrdinal(client.PlayerId,id)<0)StartCoroutine(Offer(id,Create(id)));
            }
        }
        IEnumerator Offer(string id,Peer peer)
        {
            var op=peer.Connection.CreateOffer();yield return op;if(!Eligible(id)||op.IsError){Close(id);yield break;}
            var desc=op.Desc;var set=peer.Connection.SetLocalDescription(ref desc);yield return set;if(!Eligible(id)||set.IsError){Close(id);yield break;}
            client.Send("signal","to",id,"payload",new JObject{["description"]=new JObject{["type"]="offer",["sdp"]=desc.sdp}});
        }
        void OnMessage(JObject data){if((string)data["type"]=="signal")StartCoroutine(Signal((string)data["from"],data["payload"] as JObject));}
        IEnumerator Signal(string id,JObject payload)
        {
            if(!Eligible(id)||payload==null)yield break;var peer=Create(id);
            if(payload["description"] is JObject description)
            {
                var desc=new RTCSessionDescription{type=(string)description["type"]=="offer"?RTCSdpType.Offer:RTCSdpType.Answer,sdp=(string)description["sdp"]};
                var set=peer.Connection.SetRemoteDescription(ref desc);yield return set;if(set.IsError||!Eligible(id)){Close(id);yield break;}
                peer.HasRemote=true;while(peer.Candidates.Count>0){using(var candidate=new RTCIceCandidate(peer.Candidates.Dequeue()))peer.Connection.AddIceCandidate(candidate);}
                if(desc.type==RTCSdpType.Offer)
                {
                    var op=peer.Connection.CreateAnswer();yield return op;if(op.IsError||!Eligible(id)){Close(id);yield break;}
                    var answer=op.Desc;var local=peer.Connection.SetLocalDescription(ref answer);yield return local;if(local.IsError||!Eligible(id)){Close(id);yield break;}
                    client.Send("signal","to",id,"payload",new JObject{["description"]=new JObject{["type"]="answer",["sdp"]=answer.sdp}});
                }
            }
            else if(payload["candidate"] is JObject candidate)
            {
                var init=new RTCIceCandidateInit{candidate=(string)candidate["candidate"],sdpMid=(string)candidate["sdpMid"],sdpMLineIndex=(int?)candidate["sdpMLineIndex"]};
                if(peer.HasRemote){using(var ice=new RTCIceCandidate(init))peer.Connection.AddIceCandidate(ice);}else peer.Candidates.Enqueue(init);
            }
        }
        void Close(string id)
        {
            if(!peers.TryGetValue(id,out var peer))return;peers.Remove(id);
            // WebRTC's global shutdown may dispose connections before MonoBehaviour destruction.
            try{peer.Connection.Close();}catch(ObjectDisposedException){}
            peer.Connection.Dispose();if(peer.Audio!=null){peer.Audio.Stop();Destroy(peer.Audio.gameObject);}peer.Received?.Dispose();
        }
        public void DisableMicrophone()
        {
            if(fixture!=null){StopCoroutine(fixture);fixture=null;}
            opening=false;foreach(var id in peers.Keys.ToArray())Close(id);if(device!=null)Microphone.End(device);device=null;
            localTrack?.Dispose();localTrack=null;stream?.Dispose();stream=null;if(microphone!=null){microphone.Stop();Destroy(microphone.gameObject);}microphone=null;
            if(enabledMic&&client!=null)client.Send("mic","value",false);enabledMic=false;
        }
        void OnDestroy(){if(client!=null){client.Message-=OnMessage;client.StateChanged-=Reconcile;}DisableMicrophone();if(rtcUpdate!=null)StopCoroutine(rtcUpdate);}
    }
}
