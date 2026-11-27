using System;
using System.Collections.Concurrent;
using System.IO;
using System.Net.WebSockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.EventSystems;

namespace ZolaJourney
{
    public sealed class JourneyClient : MonoBehaviour
    {
        public string ServerUrl = "http://127.0.0.1:5300";
        public string PlayerId;
        public JObject State;
        public JObject Tracks;
        public string Status = "Sunucuya bağlanılıyor…";
        public float MobileForward, MobileYaw, MobilePitch;
        public bool MobileRun;
        public float Yaw, Pitch;
        public bool LowGraphics;
        public bool WaitingForApproval;
        public event Action<JObject> Message;
        public event Action StateChanged;
        readonly ConcurrentQueue<JObject> incoming = new ConcurrentQueue<JObject>();
        readonly SemaphoreSlim sendLock = new SemaphoreSlim(1, 1);
        CancellationTokenSource cancellation;
        ClientWebSocket socket;
        float nextInput;
        JourneyWorld world;
        JourneyUI ui;
        public JObject Me => State?["players"] is JArray players ? FindPlayer(players) : null;
        JObject FindPlayer(JArray players) { foreach (JObject p in players) if ((string)p["id"] == PlayerId) return p; return null; }
        public bool Connected => socket != null && socket.State == WebSocketState.Open;
        public bool Playing => (bool?)State?["started"] == true && (bool?)State?["ended"] != true;

        void Awake()
        {
            Application.targetFrameRate = Application.isMobilePlatform ? 30 : 60;
            Application.runInBackground = true;
            Screen.orientation = ScreenOrientation.LandscapeLeft;
            const string liveServer = "https://zolagames3d.onrender.com";
            string defaultServer = Application.platform == RuntimePlatform.Android ? liveServer : ServerUrl;
            ServerUrl = PlayerPrefs.GetString("server", defaultServer);
            if (Application.platform == RuntimePlatform.Android &&
                (string.IsNullOrWhiteSpace(ServerUrl) ||
                 (Uri.TryCreate(ServerUrl, UriKind.Absolute, out var savedServer) && savedServer.IsLoopback)))
                ServerUrl = liveServer;
            foreach (var arg in Environment.GetCommandLineArgs()) if (arg.StartsWith("--server=")) ServerUrl = arg.Substring(9);
            Tracks = JObject.Parse(Resources.Load<TextAsset>("Data/tracks").text);
            world = gameObject.AddComponent<JourneyWorld>();
            gameObject.AddComponent<JourneyAudio>();
            gameObject.AddComponent<JourneyVoice>();
            ui = gameObject.AddComponent<JourneyUI>();
            gameObject.AddComponent<JourneyGuideTest>();
        }
        async void Start() { await Connect(); }
        public async Task Connect()
        {
            Disconnect();
            cancellation = new CancellationTokenSource();
            socket = new ClientWebSocket();
            var localSocket = socket;
            var token = cancellation.Token;
            try
            {
                var uri = new Uri(ServerUrl.TrimEnd('/'));
                if (uri.Scheme != "http" && uri.Scheme != "https") throw new ArgumentException("http:// veya https:// sunucu adresi gerekli.");
                var wsUri = new UriBuilder(uri) { Scheme = uri.Scheme == "https" ? "wss" : "ws" };
                Status = "Sunucuya bağlanılıyor…";
                await localSocket.ConnectAsync(wsUri.Uri, token);
                PlayerPrefs.SetString("server", ServerUrl);
                Status = "Sunucu hazır";
                _ = Receive(localSocket, token);
            }
            catch (Exception ex) { Status = "Bağlantı kurulamadı: " + ex.Message; Debug.LogWarning(Status); }
        }
        async Task Receive(ClientWebSocket target, CancellationToken token)
        {
            var buffer = new byte[16384];
            try
            {
                while (!token.IsCancellationRequested && target.State == WebSocketState.Open)
                {
                    using (var stream = new MemoryStream())
                    {
                        WebSocketReceiveResult result;
                        do
                        {
                            result = await target.ReceiveAsync(new ArraySegment<byte>(buffer), token);
                            if (result.MessageType == WebSocketMessageType.Close) { incoming.Enqueue(new JObject { ["type"] = "disconnected" }); return; }
                            stream.Write(buffer, 0, result.Count);
                            if (stream.Length > 2 * 1024 * 1024) throw new IOException("Sunucu mesajı boyutu aşıldı.");
                        } while (!result.EndOfMessage);
                        if (result.MessageType == WebSocketMessageType.Text) incoming.Enqueue(JObject.Parse(Encoding.UTF8.GetString(stream.ToArray())));
                    }
                }
            }
            catch (OperationCanceledException) { }
            catch (Exception ex) { incoming.Enqueue(new JObject { ["type"] = "disconnected", ["message"] = ex.Message }); }
        }
        public void Send(string type, params object[] pairs)
        {
            var data = new JObject { ["type"] = type };
            for (int i = 0; i + 1 < pairs.Length; i += 2) data[(string)pairs[i]] = pairs[i + 1] == null ? JValue.CreateNull() : JToken.FromObject(pairs[i + 1]);
            _ = SendAsync(data);
        }
        async Task SendAsync(JObject data)
        {
            var target = socket;
            if (target == null || target.State != WebSocketState.Open) return;
            await sendLock.WaitAsync();
            try
            {
                if (target.State != WebSocketState.Open) return;
                var bytes = Encoding.UTF8.GetBytes(data.ToString(Newtonsoft.Json.Formatting.None));
                await target.SendAsync(new ArraySegment<byte>(bytes), WebSocketMessageType.Text, true, cancellation.Token);
            }
            catch (Exception ex) { Debug.LogWarning("Mesaj gönderilemedi: " + ex.Message); }
            finally { sendLock.Release(); }
        }
        void Update()
        {
            while (incoming.TryDequeue(out var data))
            {
                string type = (string)data["type"];
                if (type == "hello") PlayerId = (string)data["id"];
                else if (type == "state") { State = data; StateChanged?.Invoke(); }
                else if (type == "waiting") { WaitingForApproval=true;Status="Katılım onayı bekleniyor…"; }
                else if (type == "joined") { WaitingForApproval=false;Status="Odaya katıldın: "+data["room"]; }
                else if (type == "error" || type == "rejected") { WaitingForApproval=false;Status = (string)data["message"]; }
                else if (type == "left" || type == "disconnected") { WaitingForApproval=false;State = null; Status = type == "left" ? "Odadan ayrıldın." : "Bağlantı kesildi. Yeniden bağlan."; StateChanged?.Invoke(); }
                Message?.Invoke(data);
            }
            if (!Playing || Me == null) { Cursor.lockState = CursorLockMode.None; Cursor.visible = true; return; }
            bool typing = ui != null && (ui.Typing || ui.GuideVisible);
            if (!typing)
            {
                if (Input.GetKeyDown(KeyCode.Escape) || Input.GetKeyDown(KeyCode.P)) Send("pause", "value", !(bool)Me["paused"]);
                if (Input.GetKeyDown(KeyCode.E)) Send("take");
                if (Input.GetKeyDown(KeyCode.Q)) Send("drop");
                if (Input.GetKeyDown(KeyCode.F)) Send("use");
                if (Input.GetKeyDown(KeyCode.B)) Send("bonus");
                if (Input.GetKeyDown(KeyCode.C)) { Yaw = 0; Pitch = 0; }
                for (int i = 0; i < 5; i++) if (Input.GetKeyDown((KeyCode)((int)KeyCode.Alpha1 + i))) Send("select", "index", i);
                if (Input.GetKeyDown(KeyCode.Space)) Send("throw");
                if (Input.GetKeyDown(KeyCode.H) || Input.GetKeyDown(KeyCode.F2)) GetComponent<JourneyAudio>().ReadStatus();
                if (Input.GetKeyDown(KeyCode.J)) GetComponent<JourneyAudio>().ReadEnvironment();
                if (Input.GetKeyDown(KeyCode.R)) GetComponent<JourneyAudio>().ReplayStory();
                if (Input.GetKeyDown(KeyCode.T)) GetComponent<JourneyAudio>().SkipStory();
            }
            bool blocked = typing || (bool)Me["paused"] || Me["pending"].Type != JTokenType.Null;
            if (!Application.isMobilePlatform && !blocked && Input.GetMouseButtonDown(0) && !EventSystem.current.IsPointerOverGameObject()) Cursor.lockState = CursorLockMode.Locked;
            if (blocked) Cursor.lockState = CursorLockMode.None;
            Cursor.visible = Cursor.lockState != CursorLockMode.Locked;
            if (!typing)
            {
                float mx = Cursor.lockState == CursorLockMode.Locked ? Input.GetAxis("Mouse X") * .035f : 0;
                float my = Cursor.lockState == CursorLockMode.Locked ? Input.GetAxis("Mouse Y") * .035f : 0;
                Yaw += mx + ((Input.GetKey(KeyCode.RightArrow) ? 1 : 0) - (Input.GetKey(KeyCode.LeftArrow) ? 1 : 0) + MobileYaw) * Time.deltaTime;
                Pitch = Mathf.Clamp(Pitch - my + ((Input.GetKey(KeyCode.DownArrow) ? 1 : 0) - (Input.GetKey(KeyCode.UpArrow) ? 1 : 0) + MobilePitch) * Time.deltaTime, -1.3f, 1.3f);
            }
            if (Time.unscaledTime >= nextInput)
            {
                nextInput = Time.unscaledTime + .05f;
                float forward = blocked ? 0 : MobileForward != 0 ? MobileForward : (Input.GetKey(KeyCode.W) ? 1 : 0) - (Input.GetKey(KeyCode.S) ? 1 : 0);
                Send("input", "forward", (int)Mathf.Sign(forward) * (forward == 0 ? 0 : 1), "run", !blocked && (MobileRun || Input.GetKey(KeyCode.LeftShift)), "yaw", Yaw, "pitch", Pitch);
            }
            world.Follow(Me, Yaw, Pitch);
        }
        public void Disconnect()
        {
            cancellation?.Cancel(); socket?.Abort(); socket?.Dispose(); cancellation?.Dispose();
            socket = null; cancellation = null; PlayerId = null; State = null;WaitingForApproval=false;
            while (incoming.TryDequeue(out _)) { }
        }
        void OnApplicationPause(bool paused) { if (paused && Playing) Send("pause", "value", true); MobileForward = MobileYaw = MobilePitch = 0; MobileRun = false; }
        void OnDestroy() { Disconnect(); }
    }
}
