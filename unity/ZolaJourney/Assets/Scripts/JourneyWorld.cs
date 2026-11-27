using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.Rendering;

namespace ZolaJourney
{
    public sealed class JourneyWorld : MonoBehaviour
    {
        JourneyClient client;
        Camera eye;
        Transform landscape;
        string currentTrack;
        readonly Dictionary<string, Material> materials = new Dictionary<string, Material>();
        readonly Dictionary<string, GameObject> items = new Dictionary<string, GameObject>();
        readonly Dictionary<string, GameObject> players = new Dictionary<string, GameObject>();
        readonly Dictionary<PrimitiveType, Mesh> meshes = new Dictionary<PrimitiveType, Mesh>();
        System.Random random;
        readonly List<Mesh> combinedMeshes=new List<Mesh>();
        public string CurrentTrack => currentTrack;
        public int DecorationCount { get; private set; }
        void Start()
        {
            client = GetComponent<JourneyClient>();
            var cameraObject = new GameObject("Player eyes", typeof(Camera), typeof(AudioListener));
            eye = cameraObject.GetComponent<Camera>(); eye.tag = "MainCamera";
            eye.nearClipPlane = .12f; eye.farClipPlane = 260; eye.fieldOfView = 68;
            eye.backgroundColor = new Color(.61f, .78f, .88f);
            eye.transform.position = new Vector3(0, 1.7f, 0);
            var sun = new GameObject("Morning sun", typeof(Light)).GetComponent<Light>();
            sun.type = LightType.Directional; sun.color = new Color(1, .97f, .90f); sun.intensity = 1.0f;
            sun.shadows = LightShadows.Soft; sun.shadowStrength = .7f; sun.transform.rotation = Quaternion.Euler(36, -38, 0);
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(.53f,.66f,.77f);
            RenderSettings.ambientEquatorColor = new Color(.40f,.47f,.40f);
            RenderSettings.ambientGroundColor = new Color(.24f,.26f,.21f);
            RenderSettings.fog = true; RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = eye.backgroundColor; RenderSettings.fogDensity = .005f;
            client.StateChanged += Sync;
            Build("Ana Parkur");
        }
        Material Mat(string name, Color color, float smoothness = .05f)
        {
            if (materials.TryGetValue(name, out var mat)) return mat;
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null) throw new InvalidOperationException("URP Lit shader bulunamadı.");
            var template=Resources.Load<Material>("Materials/JourneyLit");
            mat = template!=null ? new Material(template) : new Material(shader);
            mat.name=name;mat.enableInstancing=true;mat.SetTexture("_BaseMap",null);
            mat.SetColor("_BaseColor", color); mat.SetFloat("_Smoothness", smoothness);
            if(name.StartsWith("Ground ") && name!="Ground Dağ Yolu")
            {
                var texture=Resources.Load<Texture2D>("Art/meadow-albedo");if(texture!=null){mat.SetTexture("_BaseMap",texture);mat.SetTextureScale("_BaseMap",new Vector2(45,75));mat.SetColor("_BaseColor",Color.Lerp(Color.white,color,.25f));}
            }
            else if(name=="Limestone road")
            {
                var texture=Resources.Load<Texture2D>("Art/limestone-albedo");if(texture!=null){mat.SetTexture("_BaseMap",texture);mat.SetTextureScale("_BaseMap",new Vector2(1,2));mat.SetColor("_BaseColor",Color.white);}
            }
            materials[name] = mat; return mat;
        }
        Mesh PrimitiveMesh(PrimitiveType type)
        {
            if (meshes.TryGetValue(type, out var mesh)) return mesh;
            mesh = Resources.Load<Mesh>("Primitives/" + type);
#if UNITY_EDITOR
            if (mesh == null)
            {
                var temporary = GameObject.CreatePrimitive(type);
                mesh = temporary.GetComponent<MeshFilter>().sharedMesh;
                Destroy(temporary);
            }
#endif
            if (mesh == null) throw new InvalidOperationException("Paket geometrisi eksik: " + type);
            meshes[type] = mesh;
            return mesh;
        }
        GameObject Shape(string name, PrimitiveType type, Vector3 pos, Vector3 scale, Material mat, Transform parent = null, float yaw = 0)
        {
            var go = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
            go.transform.SetParent(parent ?? landscape, false); go.transform.localPosition = pos;
            go.transform.localScale = scale; go.transform.localRotation = Quaternion.Euler(0, yaw, 0);
            go.GetComponent<MeshFilter>().sharedMesh = PrimitiveMesh(type);
            go.GetComponent<MeshRenderer>().sharedMaterial = mat;
            DecorationCount++; return go;
        }
        float Range(float min, float max) => min + (float)random.NextDouble() * (max - min);
        bool NatureModel(string name,Vector3 position,float height)
        {
            var prefab=Resources.Load<GameObject>("Nature/"+name);if(prefab==null)return false;
            var obj=Instantiate(prefab,landscape);obj.name="Nature "+name;obj.transform.localPosition=Vector3.zero;
            var renderers=obj.GetComponentsInChildren<MeshRenderer>();if(renderers.Length==0){Destroy(obj);return false;}
            var bounds=renderers[0].bounds;foreach(var renderer in renderers)bounds.Encapsulate(renderer.bounds);
            float ratio=height/Mathf.Max(.01f,bounds.size.y);obj.transform.localScale*=ratio;
            obj.transform.localPosition=position-Vector3.up*bounds.min.y*ratio;obj.transform.localRotation=Quaternion.Euler(0,Range(0,360),0);
            foreach(var renderer in renderers)
            {
                var originals=renderer.sharedMaterials;var converted=new Material[originals.Length];
                for(int i=0;i<originals.Length;i++)
                {
                    var source=originals[i];string materialName=source!=null?source.name:name;
                    Color color=source!=null&&source.HasProperty("_BaseColor")?source.GetColor("_BaseColor"):source!=null&&source.HasProperty("_Color")?source.GetColor("_Color"):Color.white;
                    string palette=materialName.ToLowerInvariant();
                    if(palette.Contains("leaf")||palette.Contains("leaves")||palette.Contains("grass"))color=new Color(.23f,.43f,.20f);
                    else if(palette.Contains("wood")||palette.Contains("bark"))color=new Color(.34f,.23f,.15f);
                    else if(palette.Contains("rock")||palette.Contains("stone")||(name.StartsWith("rock")&&palette.Contains("dirt")))color=new Color(.43f,.46f,.43f);
                    if(name.StartsWith("crops_wheat"))color=new Color(.78f,.65f,.27f);
                    converted[i]=Mat("Nature "+(name.StartsWith("rock")?"Rock ":"")+materialName,color);
                }
                renderer.sharedMaterials=converted;DecorationCount++;
            }
            return true;
        }
        void Tree(float x, float z, bool pine, float scale = 1)
        {
            float h = Range(4, 6) * scale;
            if(NatureModel(pine?(random.Next(2)==0?"tree_pineDefaultA":"tree_pineTallA_detailed"):(random.Next(2)==0?"tree_oak":"tree_detailed"),new Vector3(x,0,z),h))return;
            Shape("Trunk", PrimitiveType.Cylinder, new Vector3(x,h*.25f,z), new Vector3(.4f*scale,h*.25f,.4f*scale),Mat("Bark", new Color(.29f,.20f,.12f)));
            if (pine)
            {
                for (int i=0;i<3;i++) Cone("Pine canopy", new Vector3(x,h*.42f+i*h*.21f,z), new Vector3((2.5f-i*.5f)*scale,h*.5f,(2.5f-i*.5f)*scale),Mat("Pine",new Color(.13f,.30f,.23f)));
            }
            else
            {
                var leaf = Mat("Leaves"+random.Next(3), new Color(.20f+Range(0,.08f),.39f+Range(0,.08f),.16f));
                Shape("Crown", PrimitiveType.Sphere,new Vector3(x,h*.75f,z),new Vector3(3.2f*scale,h*.7f,2.9f*scale),leaf);
                Shape("Crown lobe", PrimitiveType.Sphere,new Vector3(x+scale,h*.68f,z+scale*.4f),new Vector3(2.3f*scale,2.5f*scale,2.3f*scale),leaf);
            }
        }
        Mesh coneMesh;
        void Cone(string name, Vector3 pos, Vector3 scale, Material mat)
        {
            if (coneMesh == null)
            {
                var v = new List<Vector3>(); var tris = new List<int>();
                for (int i=0;i<12;i++)
                {
                    float a=i*Mathf.PI/6, b=(i+1)*Mathf.PI/6; int n=v.Count;
                    v.Add(new Vector3(Mathf.Cos(a)*.5f,0,Mathf.Sin(a)*.5f)); v.Add(new Vector3(0,1,0)); v.Add(new Vector3(Mathf.Cos(b)*.5f,0,Mathf.Sin(b)*.5f));
                    tris.Add(n);tris.Add(n+1);tris.Add(n+2);
                }
                coneMesh = new Mesh { name="Faceted cone" }; coneMesh.SetVertices(v);coneMesh.SetTriangles(tris,0);coneMesh.RecalculateNormals();
            }
            var go=new GameObject(name,typeof(MeshFilter),typeof(MeshRenderer));go.transform.SetParent(landscape,false);go.transform.localPosition=pos;go.transform.localScale=scale;
            go.GetComponent<MeshFilter>().sharedMesh=coneMesh;go.GetComponent<MeshRenderer>().sharedMaterial=mat;DecorationCount++;
        }
        void House(float x,float z,float yaw)
        {
            var root=new GameObject("Village cottage").transform;root.SetParent(landscape,false);root.localPosition=new Vector3(x,0,z);root.localRotation=Quaternion.Euler(0,yaw,0);
            var plaster=Mat("Lime plaster",new Color(.87f,.81f,.68f));var roof=Mat("Terracotta",new Color(.53f,.23f,.14f));var wood=Mat("Door wood",new Color(.24f,.14f,.08f));
            Shape("Walls",PrimitiveType.Cube,new Vector3(0,1.7f,0),new Vector3(5,3.4f,4),plaster,root);
            Shape("Foundation",PrimitiveType.Cube,new Vector3(0,.2f,0),new Vector3(5.3f,.4f,4.3f),Mat("Stone",new Color(.44f,.47f,.44f)),root);
            for(int side=-1;side<=1;side+=2){var r=Shape("Roof slope",PrimitiveType.Cube,new Vector3(side*1.4f,3.9f,0),new Vector3(3.2f,.18f,5),roof,root);r.transform.localRotation=Quaternion.Euler(0,0,-side*24);}
            Shape("Door",PrimitiveType.Cube,new Vector3(0,1,-2.03f),new Vector3(.9f,2,.1f),wood,root);
            foreach(float wx in new[]{-1.5f,1.5f})
            {
                Shape("Window frame",PrimitiveType.Cube,new Vector3(wx,2,-2.05f),new Vector3(1,.95f,.12f),wood,root);
                Shape("Window glass",PrimitiveType.Cube,new Vector3(wx,2,-2.12f),new Vector3(.8f,.75f,.04f),Mat("Glass",new Color(.24f,.48f,.54f),.65f),root);
            }
            Shape("Chimney",PrimitiveType.Cube,new Vector3(1.3f,4.6f,1),new Vector3(.55f,1.5f,.55f),plaster,root);
        }
        public void Build(string track)
        {
            currentTrack=track;DecorationCount=0;
            if(eye!=null)eye.transform.position=new Vector3(0,1.7f,(float?)client.Me?["distance"]??0);
            foreach(var mesh in combinedMeshes)Destroy(mesh);combinedMeshes.Clear();
            if(landscape!=null) { landscape.gameObject.SetActive(false); Destroy(landscape.gameObject); }
            items.Clear();players.Clear(); landscape=new GameObject("Biome - "+track).transform;
            random=new System.Random(track=="Ana Parkur"?101:track=="Dağ Yolu"?202:track=="Orman Yolu"?303:track=="Tarla Yolu"?404:505);
            int size=(int)client.Tracks[track]["size"];float length=(size-1)*8;
            bool mountain=track=="Dağ Yolu",forest=track=="Orman Yolu",field=track=="Tarla Yolu",village=track=="Köy Yolu";
            Color ground=mountain?new Color(.46f,.49f,.44f):field?new Color(.50f,.48f,.22f):forest?new Color(.23f,.34f,.20f):new Color(.40f,.53f,.26f);
            Shape("Meadow",PrimitiveType.Cube,new Vector3(0,-.3f,length*.5f),new Vector3(180,.5f,length+200),Mat("Ground "+track,ground));
            var road=Mat("Limestone road",new Color(.72f,.66f,.51f));
            for(int i=0;i<size;i++)
            {
                Shape("Path tile "+(i+1),PrimitiveType.Cube,new Vector3(0,-.025f,i*8),new Vector3(4,.16f,7.92f),road);
                for(int side=-1;side<=1;side+=2)
                {
                    Shape("Path edging",PrimitiveType.Cube,new Vector3(side*2.15f,.03f,i*8),new Vector3(.3f,.25f,7.8f),Mat("Pale stone",new Color(.65f,.65f,.57f)));
                    if(i%2==0) Shape("Trail lantern",PrimitiveType.Cylinder,new Vector3(side*2.6f,.55f,i*8),new Vector3(.14f,.55f,.14f),Mat("Lantern bronze",new Color(.30f,.25f,.13f)));
                }
                Shape("Trail sign post",PrimitiveType.Cylinder,new Vector3(-2.75f,.65f,i*8),new Vector3(.10f,.65f,.10f),Mat("Sign wood",new Color(.25f,.18f,.12f)));
                Shape("Trail sign board",PrimitiveType.Cube,new Vector3(-2.75f,1.25f,i*8),new Vector3(.8f,.6f,.10f),Mat("Sign board",new Color(.12f,.22f,.19f)));
                var sign=new GameObject("Tile number").AddComponent<TextMesh>();sign.transform.SetParent(landscape);sign.transform.position=new Vector3(-2.75f,1.25f,i*8-.065f);sign.transform.rotation=Quaternion.identity;sign.text=(i+1).ToString();sign.anchor=TextAnchor.MiddleCenter;sign.characterSize=.13f;sign.fontSize=48;sign.color=new Color(.94f,.91f,.75f);
            }
            int trees=forest?100:mountain?35:field?12:45;
            if(client.LowGraphics||Application.isMobilePlatform)trees/=2;
            for(int i=0;i<trees;i++)Tree((i%2==0?-1:1)*Range(5,35),Range(-25,length+40),mountain||forest,Range(.7f,1.5f));
            for(int i=0;i<18;i++)
            {
                float x=(i%2==0?-1:1)*Range(mountain?35:65,110),z=Range(-30,length+100),h=Range(mountain?18:8,mountain?38:18);
                if(mountain)Cone("Distant ridge",new Vector3(x,-1,z),new Vector3(Range(30,60),h,Range(30,60)),Mat("Ridge",new Color(.47f,.54f,.60f)));
                else Shape("Distant rolling hill",PrimitiveType.Sphere,new Vector3(x,-h*.55f,z),new Vector3(Range(50,85),h*2,Range(50,85)),Mat("Ridge",new Color(.32f,.43f,.36f)));
                if(mountain)Cone("Snow cap",new Vector3(x,h*.62f-1,z),new Vector3(12,h*.38f,12),Mat("Snow",new Color(.88f,.93f,.95f)));
            }
            for(int i=0;i<(client.LowGraphics?30:90);i++)
            {
                float x=(i%2==0?-1:1)*Range(3.5f,25),z=Range(-10,length+15);
                if(!NatureModel(i%2==0?"rock_largeA":"rock_largeB",new Vector3(x,0,z),Range(.35f,.85f)))Shape("Weathered rock",PrimitiveType.Sphere,new Vector3(x,.2f,z),new Vector3(Range(.5f,1.4f),Range(.3f,.9f),Range(.5f,1.3f)),Mat("Rock",new Color(.48f,.49f,.42f)),null,Range(0,360));
                if(!mountain&&i%3==0)NatureModel("plant_bushDetailed",new Vector3(x+.7f,0,z+.6f),Range(.5f,1.1f));
                if(!mountain)Shape("Wildflower",PrimitiveType.Sphere,new Vector3(x+.8f,.3f,z),new Vector3(.15f,.12f,.15f),Mat("Flowers"+(i%3),i%3==0?new Color(.86f,.64f,.20f):i%3==1?new Color(.64f,.41f,.66f):new Color(.93f,.90f,.76f)));
            }
            if(village)for(int i=0;i<12;i++)House((i%2==0?-1:1)*8,i*10,i%2==0?90:-90);
            else if(track=="Ana Parkur"){House(-14,28,90);House(18,94,-90);}
            if(field)
            {
                var wheat=Mat("Golden wheat",new Color(.78f,.63f,.22f));
                for(int side=-1;side<=1;side+=2)for(int row=0;row<12;row++)for(int col=0;col<(client.LowGraphics?10:24);col++)
                {
                    float x=side*(5+row*.8f),z=col*5;
                    if(NatureModel("crops_wheatStageB",new Vector3(x,0,z),Range(1.1f,1.5f)))continue;
                    Shape("Wheat stem",PrimitiveType.Cylinder,new Vector3(x,.7f,z),new Vector3(.055f,.7f,.055f),wheat);
                    Shape("Wheat head",PrimitiveType.Capsule,new Vector3(x,1.5f,z),new Vector3(.16f,.25f,.16f),wheat);
                }
                Shape("Tractor body",PrimitiveType.Cube,new Vector3(13,1.2f,27),new Vector3(2,1.3f,3.8f),Mat("Tractor red",new Color(.61f,.15f,.08f)));
                for(int i=0;i<4;i++)Shape("Tractor wheel",PrimitiveType.Sphere,new Vector3(13+(i%2==0?-1.1f:1.1f),.65f,26+(i<2?0:2)),new Vector3(.6f,1.2f,1.2f),Mat("Rubber",new Color(.10f,.12f,.12f)));
            }
            if(!mountain)
            {
                var water=Mat("River",new Color(.19f,.50f,.58f),.85f);
                Shape("Stream",PrimitiveType.Cube,new Vector3(23,-.12f,length*.5f),new Vector3(3,.05f,length+70),water);
                for(int i=0;i<18;i++)Shape("River shimmer",PrimitiveType.Cube,new Vector3(23,.0f,i*11),new Vector3(2,.02f,.09f),Mat("Water glint",new Color(.56f,.74f,.72f),.9f));
            }
            Shape("Finish arch left",PrimitiveType.Cube,new Vector3(-2.8f,2,length),new Vector3(.5f,4,.5f),Mat("Finish gold",new Color(.72f,.52f,.16f)));
            Shape("Finish arch right",PrimitiveType.Cube,new Vector3(2.8f,2,length),new Vector3(.5f,4,.5f),materials["Finish gold"]);
            Shape("Finish lintel",PrimitiveType.Cube,new Vector3(0,4,length),new Vector3(6,.5f,.5f),materials["Finish gold"]);
            BatchDecorations();
        }
        void BatchDecorations()
        {
            var groups=new Dictionary<Material,Dictionary<int,List<CombineInstance>>>();
            foreach(var filter in landscape.GetComponentsInChildren<MeshFilter>())
            {
                var renderer=filter.GetComponent<MeshRenderer>();if(renderer==null||filter.GetComponent<TextMesh>()!=null)continue;
                var mats=renderer.sharedMaterials;if(mats.Length==0)continue;
                int chunk=Mathf.FloorToInt(filter.transform.position.z/32);
                for(int sub=0;sub<filter.sharedMesh.subMeshCount;sub++)
                {
                    var mat=mats[Mathf.Min(sub,mats.Length-1)];if(mat==null)continue;
                    if(!groups.ContainsKey(mat))groups[mat]=new Dictionary<int,List<CombineInstance>>();
                    if(!groups[mat].ContainsKey(chunk))groups[mat][chunk]=new List<CombineInstance>();
                    groups[mat][chunk].Add(new CombineInstance{mesh=filter.sharedMesh,subMeshIndex=sub,transform=filter.transform.localToWorldMatrix});
                }
                renderer.enabled=false;
            }
            foreach(var pair in groups)
            {
                // Spatial chunks avoid one huge mesh defeating frustum culling on mobile.
                foreach(var chunk in pair.Value)
                {
                    var mesh=new Mesh{indexFormat=IndexFormat.UInt32,name=pair.Key.name+" chunk "+chunk.Key};mesh.CombineMeshes(chunk.Value.ToArray());
                    combinedMeshes.Add(mesh);
                    var go=new GameObject(mesh.name,typeof(MeshFilter),typeof(MeshRenderer));go.transform.SetParent(landscape,false);go.GetComponent<MeshFilter>().sharedMesh=mesh;go.GetComponent<MeshRenderer>().sharedMaterial=pair.Key;
                }
            }
        }
        void Sync()
        {
            var me=client.Me;if(me==null)return;
            string track=(string)me["track"];if(track!=currentTrack)Build(track);
            var visible=new HashSet<string>();
            foreach(JObject item in (JArray)client.State["items"][track])
            {
                if(item["owner"].Type!=JTokenType.Null)continue;
                string id=(string)item["id"];visible.Add(id);
                if(!items.TryGetValue(id,out var go))
                {
                    string kind=(string)item["kind"];var root=new GameObject("Pickup "+kind);root.transform.SetParent(landscape,false);
                    var color=kind=="meyve"?new Color(.82f,.23f,.12f):kind=="şişe"?new Color(.19f,.65f,.65f):kind=="kağıt"?new Color(.91f,.86f,.68f):new Color(.46f,.29f,.13f);
                    var type=kind=="meyve"?PrimitiveType.Sphere:kind=="şişe"||kind=="dal"?PrimitiveType.Cylinder:PrimitiveType.Cube;
                    Vector3 scale=kind=="dal"?new Vector3(.09f,.5f,.09f):kind=="kağıt"?new Vector3(.45f,.05f,.35f):new Vector3(.3f,.3f,.3f);
                    Shape(kind,type,new Vector3(0,.35f,0),scale,Mat("Item "+kind,color,.2f),root.transform);
                    var ring=Shape("Pickup marker",PrimitiveType.Cylinder,Vector3.zero,new Vector3(.65f,.02f,.65f),Mat("Marker",new Color(.83f,.68f,.26f)),root.transform);
                    go=root;items[id]=go;
                }
                go.transform.position=new Vector3(1.3f,.15f,(float)item["distance"]);
            }
            foreach(var pair in items)pair.Value.SetActive(visible.Contains(pair.Key));
            visible.Clear();
            foreach(JObject p in (JArray)client.State["players"])
            {
                string id=(string)p["id"];if(id==client.PlayerId||(string)p["track"]!=track)continue;visible.Add(id);
                if(!players.TryGetValue(id,out var go))
                {
                    go=new GameObject("Traveler "+(string)p["name"]);go.transform.SetParent(landscape,false);
                    Shape("Traveler coat",PrimitiveType.Capsule,new Vector3(0,.85f,0),new Vector3(.55f,.65f,.55f),Mat("Traveler teal",new Color(.12f,.49f,.49f)),go.transform);
                    Shape("Traveler head",PrimitiveType.Sphere,new Vector3(0,1.65f,0),Vector3.one*.35f,Mat("Skin",new Color(.75f,.53f,.36f)),go.transform);
                    var label=new GameObject("Name").AddComponent<TextMesh>();label.transform.SetParent(go.transform);label.transform.localPosition=new Vector3(0,2.1f,0);label.text=(string)p["name"];label.anchor=TextAnchor.MiddleCenter;label.characterSize=.12f;label.fontSize=36;
                    players[id]=go;
                }
                go.transform.position=new Vector3(-.7f,0,(float)p["distance"]);go.transform.rotation=Quaternion.Euler(0,180,0);
            }
            foreach(var pair in players)pair.Value.SetActive(visible.Contains(pair.Key));
        }
        public void Follow(JObject me,float yaw,float pitch)
        {
            if(eye==null)return;
            eye.transform.position=Vector3.Lerp(eye.transform.position,new Vector3(0,1.7f,(float)me["distance"]),1-Mathf.Exp(-18*Time.deltaTime));
            eye.transform.rotation=Quaternion.Euler(pitch*Mathf.Rad2Deg,yaw*Mathf.Rad2Deg,0);
        }
        void OnDestroy(){foreach(var mesh in combinedMeshes)Destroy(mesh);foreach(var mat in materials.Values)Destroy(mat);if(coneMesh!=null)Destroy(coneMesh);}
    }
}
