using System;
using System.Threading;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DeadDrop
{
    // Called by version.dll from its own thread. Unity objects must be made on the main thread,
    // so this only hooks events that Unity fires there, and the first one to run creates the host.
    public static class Boot
    {
        public static readonly string Version = typeof(Boot).Assembly.GetName().Version.ToString(3);
        private static int started;

        public static void Start()
        {
            Log.Init();
            Log.Info("Boot", "Dead Drop " + Version + " " + Brand.Credit + " loading");
            Application.onBeforeRender += OnMainThread;
            Canvas.willRenderCanvases += OnMainThread;
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode) => OnMainThread();

        private static void OnMainThread()
        {
            if (Interlocked.Exchange(ref started, 1) != 0) return;
            Application.onBeforeRender -= OnMainThread;
            Canvas.willRenderCanvases -= OnMainThread;
            SceneManager.sceneLoaded -= OnSceneLoaded;
            try
            {
                var host = new GameObject("DeadDrop");
                UnityEngine.Object.DontDestroyOnLoad(host);
                host.AddComponent<Host>();
            }
            catch (Exception ex)
            {
                Log.Error("Boot", "Host creation failed: " + ex);
            }
        }
    }
}
