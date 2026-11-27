using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ZolaJourney
{
    public sealed class HoldControl : MonoBehaviour, IPointerDownHandler, IPointerUpHandler
    {
        public Action<bool> Hold;
        public void OnPointerDown(PointerEventData e){Hold?.Invoke(true);}
        public void OnPointerUp(PointerEventData e){Hold?.Invoke(false);}
        void OnDisable(){Hold?.Invoke(false);}
    }
    public sealed partial class JourneyUI : MonoBehaviour
    {
        JourneyClient client;
        RectTransform safe, menu, hud, modal, controls;
        Text status, details, message, eventTimer;
        InputField playerName, grade, server, code, answer;
        Slider stamina, musicVolume, ambienceVolume;
        Font font;
        string viewKey;
        bool guideOpen;
        Action guideContinuation;
        string draftGrade="4",draftCode="";
        public bool GuideVisible => guideOpen;
        void OpenGuide(Action next)
        {
            if(playerName!=null)PlayerPrefs.SetString("name",playerName.text);
            if(grade!=null)draftGrade=grade.text;
            if(code!=null)draftCode=code.text;
            guideContinuation=next;guideOpen=true;Refresh(true);
        }
        void CloseGuide(bool proceed)
        {
            var next=proceed?guideContinuation:null;
            guideContinuation=null;guideOpen=false;Refresh(true);next?.Invoke();
        }
        void BeginJourney(bool joining)
        {
            string name=playerName.text.Trim(),room=code!=null?code.text.Trim():"";
            int level=Mathf.Clamp(int.TryParse(grade.text,out var parsed)?parsed:4,1,8);
            if (!client.Connected) { client.Status = "Bağlantıyı kontrol edip yeniden dene."; return; }
            if (name.Length == 0) { client.Status = "Oyuncu adını yaz."; return; }
            if (joining && room.Length == 0) { client.Status = "Oda kodunu yaz."; return; }
            OpenGuide(()=>{if(joining)client.Send("join","name",name,"grade",level,"code",room);else client.Send("create","name",name,"grade",level);});
        }
        Texture2D keyArt;
        Color ink=new Color(.035f,.08f,.11f,.94f), cream=new Color(.95f,.93f,.84f), teal=new Color(.12f,.49f,.47f);
        public bool Typing => EventSystem.current != null && EventSystem.current.currentSelectedGameObject != null && EventSystem.current.currentSelectedGameObject.GetComponent<InputField>() != null;
        void Start()
        {
            client=GetComponent<JourneyClient>();font=Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            var canvas=new GameObject("Journey interface",typeof(Canvas),typeof(CanvasScaler),typeof(GraphicRaycaster));
            canvas.GetComponent<Canvas>().renderMode=RenderMode.ScreenSpaceOverlay;
            var scaler=canvas.GetComponent<CanvasScaler>();scaler.uiScaleMode=CanvasScaler.ScaleMode.ScaleWithScreenSize;scaler.referenceResolution=new Vector2(1440,900);scaler.matchWidthOrHeight=.5f;
            if(EventSystem.current==null)new GameObject("Input events",typeof(EventSystem),typeof(StandaloneInputModule));
            safe=Rect("Safe area",canvas.transform);safe.anchorMin=Vector2.zero;safe.anchorMax=Vector2.one;safe.offsetMin=safe.offsetMax=Vector2.zero;
            keyArt=Resources.Load<Texture2D>("Art/journey-keyart");
            if(keyArt!=null){var bg=Rect("Menu artwork",safe);bg.anchorMin=Vector2.zero;bg.anchorMax=Vector2.one;bg.offsetMin=bg.offsetMax=Vector2.zero;var raw=bg.gameObject.AddComponent<RawImage>();raw.texture=keyArt;raw.raycastTarget=false;menuArtwork=bg.gameObject;}
            menu=Panel("Menu",safe,new Vector2(.035f,.08f),new Vector2(.43f,.93f),ink);
            hud=Panel("HUD",safe,new Vector2(.02f,.73f),new Vector2(.46f,.98f),ink);
            modal=Panel("Event",safe,new Vector2(.27f,.23f),new Vector2(.73f,.76f),ink);
            controls=Rect("Touch controls",safe);controls.anchorMin=Vector2.zero;controls.anchorMax=Vector2.one;controls.offsetMin=controls.offsetMax=Vector2.zero;
            var hudLayout=Layout(hud);details=Label(hudLayout,"",24,65);message=Label(hudLayout,"",19,70);stamina=MakeSlider(hudLayout,100,0,100,_=>{});
            status=Label(safe,"",18,32);var sr=status.rectTransform;sr.anchorMin=new Vector2(.5f,.95f);sr.anchorMax=new Vector2(.99f,.99f);sr.offsetMin=sr.offsetMax=Vector2.zero;status.alignment=TextAnchor.MiddleRight;
            BuildControls();Refresh(true);
        }
        RectTransform Rect(string name,Transform parent){var go=new GameObject(name,typeof(RectTransform));go.transform.SetParent(parent,false);return go.GetComponent<RectTransform>();}
        RectTransform Panel(string name,Transform parent,Vector2 min,Vector2 max,Color color){var r=Rect(name,parent);r.anchorMin=min;r.anchorMax=max;r.offsetMin=r.offsetMax=Vector2.zero;r.gameObject.AddComponent<Image>().color=color;return r;}
        RectTransform Layout(RectTransform panel)
        {
            var r=Rect("Content",panel);
            bool scrollable=panel==menu||panel==modal;
            if(scrollable){r.anchorMin=new Vector2(0,1);r.anchorMax=Vector2.one;r.pivot=new Vector2(.5f,1);r.offsetMin=r.offsetMax=Vector2.zero;}
            else{r.anchorMin=Vector2.zero;r.anchorMax=Vector2.one;r.offsetMin=new Vector2(22,18);r.offsetMax=new Vector2(-22,-18);}
            var l=r.gameObject.AddComponent<VerticalLayoutGroup>();l.spacing=9;l.childControlWidth=true;l.childControlHeight=true;l.childForceExpandWidth=true;l.childForceExpandHeight=false;
            if(scrollable)
            {
                l.padding=new RectOffset(22,22,18,18);
                r.gameObject.AddComponent<ContentSizeFitter>().verticalFit=ContentSizeFitter.FitMode.PreferredSize;
                if(panel.GetComponent<RectMask2D>()==null)panel.gameObject.AddComponent<RectMask2D>();
                var scroll=panel.GetComponent<ScrollRect>()??panel.gameObject.AddComponent<ScrollRect>();
                scroll.content=r;scroll.viewport=panel;scroll.horizontal=false;scroll.vertical=true;scroll.movementType=ScrollRect.MovementType.Clamped;scroll.scrollSensitivity=25;
            }
            return r;
        }
        void Clear(RectTransform panel){foreach(Transform child in panel){child.gameObject.SetActive(false);Destroy(child.gameObject);}}
        Text Label(Transform parent,string text,int size=22,float height=36)
        {
            var r=Rect("Text",parent);var t=r.gameObject.AddComponent<Text>();t.font=font;t.text=text;t.fontSize=size;t.color=cream;t.alignment=TextAnchor.MiddleLeft;t.supportRichText=false;
            var e=r.gameObject.AddComponent<LayoutElement>();e.preferredHeight=height;e.minHeight=height;return t;
        }
        Button Button(Transform parent,string text,Action click,float height=44)
        {
            var r=Rect(text,parent);r.gameObject.AddComponent<Image>().color=teal;var b=r.gameObject.AddComponent<Button>();
            var label=Label(r,text,21,height);label.alignment=TextAnchor.MiddleCenter;label.rectTransform.anchorMin=Vector2.zero;label.rectTransform.anchorMax=Vector2.one;label.rectTransform.offsetMin=label.rectTransform.offsetMax=Vector2.zero;
            r.gameObject.AddComponent<LayoutElement>().preferredHeight=height;b.onClick.AddListener(()=>click());return b;
        }
        InputField InputBox(Transform parent,string placeholder,string value="",bool numeric=false)
        {
            var r=Rect("Input",parent);r.gameObject.AddComponent<Image>().color=new Color(.13f,.20f,.23f);
            r.gameObject.AddComponent<LayoutElement>().preferredHeight=44;
            var t=Label(r,"",21,44);t.rectTransform.anchorMin=Vector2.zero;t.rectTransform.anchorMax=Vector2.one;t.rectTransform.offsetMin=new Vector2(10,0);t.rectTransform.offsetMax=new Vector2(-10,0);
            var ph=Label(r,placeholder,19,44);ph.color=new Color(.58f,.67f,.68f);ph.rectTransform.anchorMin=Vector2.zero;ph.rectTransform.anchorMax=Vector2.one;ph.rectTransform.offsetMin=new Vector2(10,0);ph.rectTransform.offsetMax=new Vector2(-10,0);
            var input=r.gameObject.AddComponent<InputField>();input.textComponent=t;input.placeholder=ph;input.text=value;input.characterLimit=128;if(numeric)input.contentType=InputField.ContentType.IntegerNumber;return input;
        }
        Slider MakeSlider(Transform parent,float value,float min,float max,Action<float> changed)
        {
            var r=Rect("Slider",parent);r.gameObject.AddComponent<Image>().color=new Color(.19f,.25f,.24f);r.gameObject.AddComponent<LayoutElement>().preferredHeight=20;
            var fill=Panel("Fill",r,Vector2.zero,Vector2.one,teal);var handle=Panel("Handle",r,Vector2.zero,Vector2.one,cream);handle.sizeDelta=new Vector2(14,0);
            var slider=r.gameObject.AddComponent<Slider>();slider.fillRect=fill;slider.handleRect=handle;slider.targetGraphic=handle.GetComponent<Image>();slider.minValue=min;slider.maxValue=max;slider.value=value;slider.onValueChanged.AddListener(v=>changed(v));return slider;
        }
        void BuildControls()
        {
            bool touch=Application.isMobilePlatform||Array.Exists(Environment.GetCommandLineArgs(),a=>a=="--touch-controls");
            void Fixed(string text,Vector2 min,Vector2 max,Action click,Action<bool> hold=null)
            {
                var b=Button(controls,text,click,55);var r=b.GetComponent<RectTransform>();r.anchorMin=min;r.anchorMax=max;r.offsetMin=r.offsetMax=Vector2.zero;
                if(hold!=null)
                {
                    var control=b.gameObject.AddComponent<HoldControl>();
                    control.Hold=hold;
                    if(!touch)b.gameObject.SetActive(false);
                }
            }
            if(!touch){var helpPanel=Panel("Control hints",controls,new Vector2(.02f,.145f),new Vector2(.62f,.195f),ink);var help=Label(helpPanel,"W/S ilerle · Shift koş · Oklar bak · E al · F kullan · Q bırak · M mikrofon",18,30);help.rectTransform.anchorMin=Vector2.zero;help.rectTransform.anchorMax=Vector2.one;help.rectTransform.offsetMin=new Vector2(12,0);help.rectTransform.offsetMax=new Vector2(-12,0);}
            Fixed("İleri",new Vector2(.02f,.14f),new Vector2(.12f,.23f),()=>{},v=>client.MobileForward=v?1:0);
            Fixed("Geri",new Vector2(.02f,.03f),new Vector2(.12f,.12f),()=>{},v=>client.MobileForward=v?-1:0);
            Fixed("Koş",new Vector2(.14f,.03f),new Vector2(.24f,.12f),()=>{},v=>client.MobileRun=v);
            Fixed("←",new Vector2(.77f,.14f),new Vector2(.86f,.23f),()=>{},v=>client.MobileYaw=v?-1:0);
            Fixed("→",new Vector2(.88f,.14f),new Vector2(.97f,.23f),()=>{},v=>client.MobileYaw=v?1:0);
            Fixed("↑",new Vector2(.77f,.25f),new Vector2(.86f,.34f),()=>{},v=>client.MobilePitch=v?-1:0);
            Fixed("↓",new Vector2(.88f,.25f),new Vector2(.97f,.34f),()=>{},v=>client.MobilePitch=v?1:0);
            Fixed("Al",new Vector2(.77f,.03f),new Vector2(.86f,.12f),()=>client.Send("take"));
            Fixed("Kullan",new Vector2(.88f,.03f),new Vector2(.97f,.12f),()=>client.Send("use"));
            Fixed("Bırak",new Vector2(.66f,.03f),new Vector2(.75f,.12f),()=>client.Send("drop"));
            Fixed("Ayarlar",new Vector2(.88f,.88f),new Vector2(.98f,.95f),()=>client.Send("pause","value",true));
            for(int i=0;i<5;i++){int slot=i;Fixed((i+1).ToString(),new Vector2(.29f+i*.067f,.03f),new Vector2(.35f+i*.067f,.095f),()=>client.Send("select","index",slot));}
        }
        void Update()
        {
            var rect=Screen.safeArea;safe.anchorMin=new Vector2(rect.x/Screen.width,rect.y/Screen.height);safe.anchorMax=new Vector2(rect.xMax/Screen.width,rect.yMax/Screen.height);
            status.text=client.Status + (Application.isMobilePlatform ? " · v" + Application.version : "");
            if(menuArtwork!=null)menuArtwork.SetActive(client.State==null);
            Refresh(false);
            var me=client.Me;if(me==null)return;
            details.text=$"{me["track"]}  ·  Kare {me["square"]}\nYıldız {me["stars"]}  ·  Puan {me["score"]}  ·  Yumurta {me["eggs"]}";
            message.text=(string)me["message"]+"\nÇanta: "+string.Join(" · ",((JArray)me["inventory"]).Select((p,i)=>(i==(int)me["selected"]?"▶ ":"")+(string)p["kind"]));
            stamina.value=(float)me["stamina"];
            if(eventTimer!=null&&me["pending"] is JObject pending)
            {
                long now=DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();eventTimer.text="Kalan süre: "+Math.Max(0,((long)pending["expires"]-now)/1000)+" sn";
                if((string)pending["type"]=="combat")eventTimer.text+="  ·  İsabet "+pending["hits"]+"/3  ·  Hedef "+Mathf.RoundToInt((now%1600)/16f)+"% (yeşil: 27–73%)";
            }
        }
        public void Refresh(bool force)
        {
            if(menu==null)return;
            var me=client.Me;var pending=me?["pending"] as JObject;
            string key=client.WaitingForApproval?"waiting":client.State==null?"welcome":(bool)client.State["ended"]?"finish":!(bool)client.State["started"]?"lobby:"+client.State["requests"]+":"+client.State["players"]:me==null?"waiting":(bool)me["paused"]?"paused":pending!=null?"event:"+pending["type"]+pending["prompt"]+pending["categories"]:"playing";
            if(guideOpen)key="guide";
            if(!force&&viewKey==key)return;viewKey=key;answer=null;eventTimer=null;
            accessibilityDirty=true;
            bool welcome=key=="welcome",lobby=key.StartsWith("lobby"),waiting=key=="waiting",finish=key=="finish";
            menu.gameObject.SetActive(guideOpen||welcome||lobby||waiting||finish);hud.gameObject.SetActive(!guideOpen&&client.Playing&&me!=null);
            menu.anchorMin=guideOpen?new Vector2(.06f,.05f):new Vector2(.035f,.08f);menu.anchorMax=guideOpen?new Vector2(.94f,.95f):new Vector2(.43f,.93f);
            modal.gameObject.SetActive(!guideOpen&&(key=="paused"||key.StartsWith("event")));controls.gameObject.SetActive(!guideOpen&&client.Playing&&me!=null&&!(bool)me["paused"]);
            modal.anchorMin=key=="paused"?new Vector2(.25f,.08f):new Vector2(.27f,.23f);modal.anchorMax=key=="paused"?new Vector2(.75f,.92f):new Vector2(.73f,.76f);
            if(guideOpen)
            {
                Clear(menu);var l=Layout(menu);
                var guide=JObject.Parse(Resources.Load<TextAsset>("Data/howto").text);
                Label(l,(string)guide["title"],30,65);
                Label(l,"Oyuna geçmeden önce oku. Aşağı kaydırarak tüm bölümleri görebilirsin.",20,60);
                foreach(JObject section in (JArray)guide["sections"])
                {
                    string paragraph=(string)section["text"];
                    Label(l,(string)section["title"],24,45);
                    Label(l,paragraph,21,Mathf.Max(110,((paragraph.Length+47)/48)*29));
                }
                Button(l,"Bilgilerime dön",()=>CloseGuide(false));
                Button(l,guideContinuation!=null?"Okudum, devam et":"Anladım, geri dön",()=>CloseGuide(true));
                Canvas.ForceUpdateCanvases();menu.GetComponent<ScrollRect>().verticalNormalizedPosition=1;
            }
            else if(welcome)
            {
                Clear(menu);var l=Layout(menu);Label(l,"MACERAYA YOLCULUK",32,56);Label(l,"Beş rota · Bir büyük macera",19,32);
                server=InputBox(l,"Sunucu adresi",client.ServerUrl);Button(l,"Sunucuya bağlan",()=>{client.ServerUrl=server.text;_ = client.Connect();});
                playerName=InputBox(l,"Oyuncu adı",PlayerPrefs.GetString("name","Gezgin"));grade=InputBox(l,"Sınıf 1–8",draftGrade,true);
                Button(l,"Yeni yolculuk",()=>BeginJourney(false));
                code=InputBox(l,"Oda kodu",draftCode);Button(l,"Odaya katıl",()=>BeginJourney(true));
                Button(l,"Nasıl oynanır?",()=>OpenGuide(null));
                Label(l,Application.isMobilePlatform ? "Sunucu hazır olduğunda Yeni yolculuk düğmesine dokun. Kılavuzun sonunda Okudum, devam et düğmesini seç." : "PC: W/S · Fare/oklar · Shift\nE al · F kullan · Q bırak · P ayarlar",18,90);
            }
            else if(lobby)
            {
                Clear(menu);var l=Layout(menu);Label(l,"Oda "+client.State["id"],30,50);
                foreach(JObject p in (JArray)client.State["players"])Label(l,(string)p["name"],21,30);
                bool host=(string)client.State["host"]==client.PlayerId;
                foreach(JObject r in (JArray)client.State["requests"])
                {
                    Label(l,(string)r["name"]+" katılmak istiyor",19,28);
                    if(host){string id=(string)r["id"];Button(l,"Kabul et",()=>client.Send("approve","id",id,"accept",true),36);Button(l,"Reddet",()=>client.Send("approve","id",id,"accept",false),36);}
                }
                Button(l,"Nasıl oynanır?",()=>OpenGuide(null));
                if(host)Button(l,"Yolculuğa başla",()=>client.Send("start"));else Label(l,"Kurucunun başlatması bekleniyor.",20,48);
                Button(l,"Odadan ayrıl",()=>client.Send("leave"));
            }
            else if(finish)
            {
                Clear(menu);var l=Layout(menu);Label(l,"Yolculuk tamamlandı!",30,50);
                foreach(JObject p in ((JArray)client.State["players"]).OrderByDescending(p=>(int)p["score"]).ThenByDescending(p=>(int)p["stars"]).ThenByDescending(p=>(float)p["totalProgress"]))Label(l,$"{p["name"]} · {p["stars"]} yıldız · {p["score"]} puan",20,40);
                if((string)client.State["host"]==client.PlayerId)Button(l,"Yeni yolculuk",()=>client.Send("restart"));Button(l,"Odadan ayrıl",()=>client.Send("leave"));
            }
            else if(waiting){Clear(menu);var l=Layout(menu);Label(l,"Katılım onayı bekleniyor…",24,80);Button(l,"İptal et",()=>client.Send("leave"));}
            else if(key=="paused")
            {
                Clear(modal);var l=Layout(modal);Label(l,GetComponent<JourneyAudio>().StoryPlaying?"Parkurun hikâyesi":"Yolculuk duraklatıldı",28,48);
                if(GetComponent<JourneyAudio>().StoryPlaying){var audioData=JObject.Parse(Resources.Load<TextAsset>("Data/audio-manifest").text);Label(l,(string)audioData["stories"][(string)me["track"]],19,100);}
                Button(l,"Devam et / hikâyeyi geç",()=>{GetComponent<JourneyAudio>().SkipStory();client.Send("pause","value",false);});
                Label(l,"Müzik",19,25);musicVolume=MakeSlider(l,GetComponent<JourneyAudio>().MusicVolume,0,1,v=>GetComponent<JourneyAudio>().MusicVolume=v);
                Label(l,"Doğa sesleri",19,25);ambienceVolume=MakeSlider(l,GetComponent<JourneyAudio>().AmbienceVolume,0,1,v=>GetComponent<JourneyAudio>().AmbienceVolume=v);
                Button(l,client.LowGraphics?"Grafik: hafif":"Grafik: yüksek",()=>{client.LowGraphics=!client.LowGraphics;GetComponent<JourneyWorld>().Build((string)me["track"]);Refresh(true);});
                Button(l,"Parkur bonusu",()=>{client.Send("pause","value",false);client.Send("bonus");});
                Button(l,"Durumunu dinle",()=>GetComponent<JourneyAudio>().ReadStatus());
                Button(l,"Canlı mikrofon",()=>GetComponent<JourneyVoice>().ToggleMicrophone());
                Button(l,"Odadan ayrıl",()=>client.Send("leave"));
            }
            else if(pending!=null)
            {
                Clear(modal);var l=Layout(modal);string type=(string)pending["type"];Label(l,type=="card"?"Kartını seç":type=="question"?(string)pending["prompt"]:"Kapışma · "+pending["enemy"],27,80);eventTimer=Label(l,"",19,50);
                if(type=="card")foreach(string cat in (JArray)pending["categories"]){string category=cat;Button(l,category,()=>client.Send("card","category",category));}
                if(type=="question"){answer=InputBox(l,"Yanıtın");Button(l,"Yanıtla",()=>client.Send("answer","answer",answer.text));Button(l,"Soruyu dinle",()=>GetComponent<JourneyAudio>().ReadQuestion());}
                if(type=="combat"){Button(l,"Yumurta at",()=>client.Send("throw"));Button(l,"Bilge Adam · 1 yıldız",()=>client.Send("wise"));Button(l,"Geri çekil",()=>client.Send("retreat"));}
            }
        }
        GameObject menuArtwork;
    }
}
