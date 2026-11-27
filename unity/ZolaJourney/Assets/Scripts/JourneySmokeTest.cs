using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace ZolaJourney
{
    // Runs only when a built player is explicitly started with --smoke-test.
    // Drives the real Unity client against the real server; does not replace server rules.
    public sealed class JourneySmokeTest : MonoBehaviour
    {
        readonly List<string> errors=new List<string>();
        readonly HashSet<string> seen=new HashSet<string>();
        string output;
        bool active;
        IEnumerator Start()
        {
            active=Array.Exists(Environment.GetCommandLineArgs(),a=>a=="--smoke-test");if(!active)yield break;
            output=Path.Combine(Application.persistentDataPath,"SmokeTest");
            foreach(var arg in Environment.GetCommandLineArgs())if(arg.StartsWith("--test-output="))output=arg.Substring(14);
            Directory.CreateDirectory(output);Application.logMessageReceived+=OnLog;
            var client=GetComponent<JourneyClient>();float began=Time.realtimeSinceStartup;
            while(!client.Connected&&Time.realtimeSinceStartup-began<30)yield return null;
            if(!client.Connected){Fail("WebSocket connection did not open.");yield break;}
            client.Send("create","name","Unity Test Gezgini","grade",4);
            while(client.State==null&&Time.realtimeSinceStartup-began<40)yield return null;
            if(client.State==null){Fail("Room was not created.");yield break;}
            client.Send("start");
            while(!client.Playing&&Time.realtimeSinceStartup-began<45)yield return null;
            if(!client.Playing){Fail("Room did not start.");yield break;}
            var answers=new Dictionary<string,string>();
            foreach(var arg in Environment.GetCommandLineArgs())if(arg.StartsWith("--answer-fixture="))
            {
                var bank=JObject.Parse(File.ReadAllText(arg.Substring(17)));
                foreach(var category in bank.Properties())foreach(JArray q in (JArray)category.Value)answers[(string)q[2]]=(string)q[3];
            }
            float nextAction=0;bool finished=false;
            while(Time.realtimeSinceStartup-began<480)
            {
                var me=client.Me;if(me==null){yield return null;continue;}
                if((bool?)client.State?["ended"]==true){finished=true;break;}
                var audio=GetComponent<JourneyAudio>();audio.SkipStory();
                if((bool)me["paused"]){client.Send("pause","value",false);yield return new WaitForSeconds(.2f);continue;}
                string track=(string)me["track"];
                if(seen.Add(track))
                {
                    Debug.Log("ZOLA_TEST_TRACK "+track);yield return new WaitForEndOfFrame();
                    JourneyCapture.Save(Path.Combine(output,"track-"+seen.Count+".png"));
                }
                var pending=me["pending"] as JObject;
                if(pending!=null)
                {
                    client.MobileForward=0;client.MobileRun=false;
                    if(Time.realtimeSinceStartup>=nextAction)
                    {
                        nextAction=Time.realtimeSinceStartup+.4f;string type=(string)pending["type"];
                        if(type=="card")client.Send("card","category",(string)pending["categories"][0]);
                        else if(type=="question")client.Send("answer","answer",answers.TryGetValue((string)pending["prompt"],out var a)?a:"12");
                        else if(type=="combat")client.Send("retreat");
                    }
                }
                else {client.MobileForward=1;client.MobileRun=true;}
                yield return null;
            }
            client.MobileForward=0;client.MobileRun=false;
            if(!finished||seen.Count!=5){Fail("Journey did not finish across five tracks.");yield break;}
            yield return new WaitForEndOfFrame();JourneyCapture.Save(Path.Combine(output,"finish.png"));
            client.Send("restart");yield return new WaitForSeconds(1);
            bool reset=(bool?)client.State?["started"]==false&&(int?)client.Me?["stars"]==0&&(int?)client.Me?["eggs"]==5;
            var result=new JObject{["ok"]=finished&&seen.Count==5&&reset&&errors.Count==0,["tracks"]=new JArray(seen),["seconds"]=Time.realtimeSinceStartup-began,["finish"]=finished,["restart"]=reset,["errors"]=new JArray(errors),["editorVersion"]=Application.unityVersion,["platform"]=Application.platform.ToString()};
            File.WriteAllText(Path.Combine(output,"unity-journey-result.json"),result.ToString());
            Debug.Log("ZOLA_TEST_RESULT "+result);yield return new WaitForSeconds(2);Application.Quit((bool)result["ok"]?0:1);
        }
        void Fail(string why){File.WriteAllText(Path.Combine(output,"unity-journey-result.json"),new JObject{["ok"]=false,["error"]=why,["tracks"]=new JArray(seen),["errors"]=new JArray(errors)}.ToString());Debug.LogError(why);Application.Quit(1);}
        void OnLog(string message,string stack,LogType type){if(type==LogType.Error||type==LogType.Exception)errors.Add(message+"\n"+stack);}
        void OnDestroy(){if(active)Application.logMessageReceived-=OnLog;}
    }
}
