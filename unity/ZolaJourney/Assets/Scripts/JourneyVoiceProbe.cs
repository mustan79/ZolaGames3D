using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace ZolaJourney
{
    public sealed class JourneyVoiceProbe : MonoBehaviour
    {
        string role,folder,phase="connecting";
        JourneyClient client;JourneyVoice voice;
        readonly List<string> errors=new List<string>();
        readonly Dictionary<string,string> answers=new Dictionary<string,string>();
        ulong firstBytes,reconnectedBytes;double firstEnergy,reconnectedEnergy;
        bool separated;
        IEnumerator Start()
        {
            foreach(var arg in Environment.GetCommandLineArgs())
            {
                if(arg.StartsWith("--voice-test-role="))role=arg.Substring(18);
                if(arg.StartsWith("--test-output="))folder=arg.Substring(14);
                if(arg.StartsWith("--answer-fixture=")){var bank=JObject.Parse(File.ReadAllText(arg.Substring(17)));foreach(var cat in bank.Properties())foreach(JArray q in (JArray)cat.Value)answers[(string)q[2]]=(string)q[3];}
            }
            if(role==null)yield break;
            Directory.CreateDirectory(folder);Application.logMessageReceived+=OnLog;client=GetComponent<JourneyClient>();voice=GetComponent<JourneyVoice>();
            float began=Time.realtimeSinceStartup;
            while(!client.Connected&&Time.realtimeSinceStartup-began<30)yield return null;
            if(!client.Connected){Finish(false,"WebSocket did not connect.");yield break;}
            if(role=="host")
            {
                client.Send("create","name","Unity Voice Host");
                while(client.State==null&&Time.realtimeSinceStartup-began<40)yield return null;
                if(client.State==null){Finish(false,"Host room not created.");yield break;}
                string room=Path.Combine(folder,"room.txt");File.WriteAllText(room+".tmp",(string)client.State["id"]);File.Move(room+".tmp",room);
                while(((JArray)client.State["players"]).Count<2&&Time.realtimeSinceStartup-began<70)
                {
                    foreach(JObject request in (JArray)client.State["requests"])if((string)request["name"]=="Unity Voice Guest")client.Send("approve","id",(string)request["id"],"accept",true);
                    yield return new WaitForSeconds(.1f);
                }
                if(((JArray)client.State["players"]).Count<2){Finish(false,"Guest not approved.");yield break;}
                client.Send("start");
            }
            else
            {
                string room=Path.Combine(folder,"room.txt");while(!File.Exists(room)&&Time.realtimeSinceStartup-began<40)yield return null;
                if(!File.Exists(room)){Finish(false,"Room fixture not available.");yield break;}
                client.Send("join","name","Unity Voice Guest","code",File.ReadAllText(room));
            }
            while(!client.Playing&&Time.realtimeSinceStartup-began<80)yield return null;
            if(!client.Playing){Finish(false,"Two-player room did not start.");yield break;}
            yield return voice.EnableTestTone(role=="host"?440:660);
            while(Time.realtimeSinceStartup-began<180)
            {
                GetComponent<JourneyAudio>().SkipStory();if((bool?)client.Me?["paused"]==true)client.Send("pause","value",false);
                var other=Read(role=="host"?"guest":"host");
                if(phase=="connecting"&&voice.ConnectedPeers>0)
                {
                    yield return voice.ReadInbound((bytes,energy)=>{firstBytes=bytes;firstEnergy=energy;});
                    if(firstBytes>500&&firstEnergy>0){phase="near";Write();}
                }
                if(role=="host")
                {
                    if(phase=="near"&&(string)other?["phase"]=="near"){phase="walking-far";client.MobileForward=1;client.MobileRun=true;Write();}
                    if(phase=="walking-far"&&(float)client.Me["distance"]>14&&voice.PeerCount==0){client.MobileForward=0;client.MobileRun=false;separated=true;phase="far";Write();}
                    if(phase=="far"&&(string)other?["phase"]=="far")
                    {
                        var pending=client.Me["pending"] as JObject;
                        if((string)pending?["type"]=="card")client.Send("card","category",(string)pending["categories"][0]);
                        else if((string)pending?["type"]=="question")client.Send("answer","answer",answers.TryGetValue((string)pending["prompt"],out var answer)?answer:"12");
                        else if(pending==null){phase="returning";client.MobileForward=-1;Write();}
                    }
                    if(phase=="returning"&&voice.ConnectedPeers>0){client.MobileForward=0;phase="checking-reconnect";Write();}
                }
                else
                {
                    if(phase=="near"&&(string)other?["phase"]=="far"&&voice.PeerCount==0){separated=true;phase="far";Write();}
                    if(phase=="far"&&voice.ConnectedPeers>0){phase="checking-reconnect";Write();}
                }
                if(phase=="checking-reconnect")
                {
                    yield return voice.ReadInbound((bytes,energy)=>{reconnectedBytes=bytes;reconnectedEnergy=energy;});
                    if(reconnectedBytes>500&&reconnectedEnergy>0){phase="reconnected";Write();}
                }
                if(phase=="reconnected"&&((string)other?["phase"]=="reconnected"||(bool?)other?["ok"]==true)){Finish(errors.Count==0&&separated,null);yield return new WaitForSeconds(3);Application.Quit(errors.Count==0&&separated?0:1);yield break;}
                yield return new WaitForSecondsRealtime(.15f);
            }
            Finish(false,"Voice fixture timeout at "+phase);
        }
        JObject Read(string who){try{return JObject.Parse(File.ReadAllText(Path.Combine(folder,who+".json")));}catch{return null;}}
        void Write(){File.WriteAllText(Path.Combine(folder,role+".json"),new JObject{["phase"]=phase,["role"]=role,["firstBytes"]=(long)firstBytes,["firstEnergy"]=firstEnergy,["separated"]=separated,["reconnectedBytes"]=(long)reconnectedBytes,["reconnectedEnergy"]=reconnectedEnergy,["errors"]=new JArray(errors)}.ToString());}
        void Finish(bool ok,string error){Write();var data=Read(role);data["ok"]=ok;data["error"]=error;File.WriteAllText(Path.Combine(folder,role+".json"),data.ToString());Debug.Log("ZOLA_VOICE_TEST_RESULT "+data);if(!ok)Application.Quit(1);}
        void OnLog(string message,string stack,LogType type){if(type==LogType.Error||type==LogType.Exception)errors.Add(message+"\n"+stack);}
        void OnDestroy(){if(role!=null)Application.logMessageReceived-=OnLog;}
    }
}
