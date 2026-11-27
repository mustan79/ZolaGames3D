using System;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace ZolaJourney
{
    public static class JourneyCapture
    {
        // A hidden standalone window has no useful backbuffer. Submit an actual
        // URP camera render request instead, including the same game Canvas.
        public static void Save(string path)
        {
            var camera=Camera.main;if(camera==null)throw new InvalidOperationException("No gameplay camera.");
            var canvas=UnityEngine.Object.FindFirstObjectByType<Canvas>();
            var oldMode=canvas.renderMode;var oldCamera=canvas.worldCamera;float oldPlane=canvas.planeDistance;
            var target=new RenderTexture(1440,900,24,RenderTextureFormat.ARGB32){name="Journey test capture"};target.Create();
            var oldActive=RenderTexture.active;
            Texture2D image=null;
            try
            {
                canvas.renderMode=RenderMode.ScreenSpaceCamera;canvas.worldCamera=camera;canvas.planeDistance=.5f;Canvas.ForceUpdateCanvases();
                var request=new UniversalRenderPipeline.SingleCameraRequest{destination=target};
                RenderPipeline.SubmitRenderRequest(camera,request);
                RenderTexture.active=target;image=new Texture2D(target.width,target.height,TextureFormat.RGB24,false);
                image.ReadPixels(new Rect(0,0,target.width,target.height),0,0);image.Apply();
                float sum=0,squares=0;int count=0;
                for(int y=0;y<image.height;y+=30)for(int x=0;x<image.width;x+=30){var p=image.GetPixel(x,y);float v=(p.r+p.g+p.b)/3;sum+=v;squares+=v*v;count++;}
                float mean=sum/count,variance=squares/count-mean*mean;
                File.WriteAllBytes(path,image.EncodeToPNG());
                if(mean<.01f||variance<.0001f)throw new InvalidOperationException("Capture is black or flat: "+path);
                Debug.Log($"ZOLA_RENDER_CAPTURE {Path.GetFileName(path)} mean={mean:F4} variance={variance:F4}");
            }
            finally
            {
                canvas.renderMode=oldMode;canvas.worldCamera=oldCamera;canvas.planeDistance=oldPlane;Canvas.ForceUpdateCanvases();
                RenderTexture.active=oldActive;target.Release();UnityEngine.Object.Destroy(target);if(image!=null)UnityEngine.Object.Destroy(image);
            }
        }
    }
}
