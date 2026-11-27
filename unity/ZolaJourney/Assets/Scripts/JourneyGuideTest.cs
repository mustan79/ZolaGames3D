using System;
using System.Collections;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace ZolaJourney
{
    // Synthetic UI acceptance, active only for an explicitly launched --guide-test player.
    public sealed class JourneyGuideTest : MonoBehaviour
    {
        string output,oldName;bool hadName,active;
        Button FindButton(string label)=>FindObjectsByType<Button>(FindObjectsInactive.Exclude,FindObjectsSortMode.None).FirstOrDefault(b=>b.GetComponentInChildren<Text>()?.text==label);
        InputField FindInput(string label)=>FindObjectsByType<InputField>(FindObjectsInactive.Exclude,FindObjectsSortMode.None).FirstOrDefault(i=>(i.placeholder as Text)?.text==label);
        void Restore(){if(!active)return;if(hadName)PlayerPrefs.SetString("name",oldName);else PlayerPrefs.DeleteKey("name");PlayerPrefs.Save();}
        void Result(bool ok,string message)
        {
            Restore();File.WriteAllText(Path.Combine(output,"unity-guide-result.json"),new JObject{["ok"]=ok,["message"]=message,["editorVersion"]=Application.unityVersion,["checks"]=new JArray("guide before create","back keeps name and grade","no room before acknowledgement","scrollable continue button","acknowledgement creates lobby","guide can reopen")}.ToString());
            Application.Quit(ok?0:1);
        }
        IEnumerator Start()
        {
            active=Array.Exists(Environment.GetCommandLineArgs(),a=>a=="--guide-test");if(!active)yield break;
            output=Path.Combine(Application.persistentDataPath,"GuideTest");
            foreach(var arg in Environment.GetCommandLineArgs())if(arg.StartsWith("--test-output="))output=arg.Substring(14);
            Directory.CreateDirectory(output);hadName=PlayerPrefs.HasKey("name");oldName=PlayerPrefs.GetString("name","");
            var client=GetComponent<JourneyClient>();float deadline=Time.realtimeSinceStartup+30;
            while((!client.Connected||FindButton("Yeni yolculuk")==null)&&Time.realtimeSinceStartup<deadline)yield return null;
            if(!client.Connected){Result(false,"Server unavailable");yield break;}
            FindInput("Oyuncu adı").text="Kılavuz Test Gezgini";FindInput("Sınıf 1–8").text="6";
            FindButton("Yeni yolculuk").onClick.Invoke();yield return null;
            if(!GetComponent<JourneyUI>().GuideVisible||client.State!=null){Result(false,"Guide did not gate room creation");yield break;}
            JourneyCapture.Save(Path.Combine(output,"guide-top.png"));
            FindButton("Bilgilerime dön").onClick.Invoke();yield return null;
            if(FindInput("Oyuncu adı")?.text!="Kılavuz Test Gezgini"||FindInput("Sınıf 1–8")?.text!="6"){Result(false,"Back lost entered identity");yield break;}
            FindButton("Yeni yolculuk").onClick.Invoke();yield return new WaitForSeconds(.5f);
            if(client.State!=null){Result(false,"Room created before acknowledgement");yield break;}
            var scroll=FindObjectsByType<ScrollRect>(FindObjectsInactive.Exclude,FindObjectsSortMode.None).First(s=>s.gameObject.name=="Menu");
            scroll.verticalNormalizedPosition=0;yield return new WaitForEndOfFrame();
            var button=FindButton("Okudum, devam et");var point=RectTransformUtility.WorldToScreenPoint(null,button.transform.position);
            if(point.y<0||point.y>Screen.height){Result(false,"Continue button cannot be scrolled into view");yield break;}
            JourneyCapture.Save(Path.Combine(output,"guide-bottom.png"));button.onClick.Invoke();
            deadline=Time.realtimeSinceStartup+15;while(client.State==null&&Time.realtimeSinceStartup<deadline)yield return null;
            if(client.State==null||(bool)client.State["started"]){Result(false,"Acknowledgement did not reach lobby");yield break;}
            FindButton("Nasıl oynanır?").onClick.Invoke();yield return null;
            if(!GetComponent<JourneyUI>().GuideVisible){Result(false,"Guide cannot reopen");yield break;}
            FindButton("Bilgilerime dön").onClick.Invoke();client.Send("leave");Result(true,"Native Unity guide flow passed");
        }
        void OnDestroy(){Restore();}
    }
}
