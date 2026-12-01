using UnityEngine;

namespace ProbablyOverhaul.Adapters.Vanilla;

/// <summary>The installed game's IMod entry. Unity runs the first continuation after the loader's synchronous enable pass.</summary>
public sealed class ProbablyOverhaulMod : IMod
{
    private string modId;
    private InstalledGameContent content;
    private ContentStartup startup;
    private GameObject root;
    private InstalledRunMenu menu;
    private ProbablyOverhaul.Audio.UnityAudioHost audio;

    public void Init(ModManifest manifest) => modId = manifest.ID;

    public void OnEnable()
    {
        if (content != null) return;
        content = new InstalledGameContent(Debug.LogException);
        try
        {
            VanillaRunQueries.Install();
            ModHelper.Expose(modId, InstalledGameContent.ServiceKey, content);
            root = new GameObject("ProbablyOverhaul registration");
            Object.DontDestroyOnLoad(root);
            startup = root.AddComponent<ContentStartup>();
            startup.Begin = content.BeginLoad;
            startup.Abort = OnDisable;
            startup.Publish = () =>
            {
                try
                {
                    if (!content.TryPublish()) return false;
                    startup = null;
                    audio = root.AddComponent<ProbablyOverhaul.Audio.UnityAudioHost>();
                    audio.Initialize(content.Framework.Results.Get(Content.BuiltInFlows.Audio));
                    content.AudioSystem = audio.System;
                    menu = root.AddComponent<InstalledRunMenu>();
                    menu.StartHosting(content, audio.System);
                    Debug.Log("[ProbablyOverhaul] Framework content published.");
                    return true;
                }
                catch { OnDisable(); throw; }
            };
        }
        catch { OnDisable(); throw; }
    }

    public void OnDisable()
    {
        if (content == null) return;
        try
        {
            if (startup != null) { startup.Begin = null; startup.Publish = null; }
            menu?.StopHosting();
            ModHelper.Expose(modId, InstalledGameContent.ServiceKey, null);
        }
        finally
        {
            VanillaRunQueries.Uninstall();
            try { audio?.Shutdown(); }
            finally
            {
                if (root != null) Object.Destroy(root);
                root = null; menu = null; audio = null; startup = null;
                content.AudioSystem = null; content.Stop(); content = null;
            }
        }
    }
}

internal sealed class ContentStartup : MonoBehaviour
{
    internal System.Action Begin;
    internal System.Func<bool> Publish;
    internal System.Action Abort;
    private void Start()
    {
        try { Begin?.Invoke(); }
        catch { Abort?.Invoke(); throw; }
        finally { Begin = null; }
    }
    private void Update()
    {
        if (Publish == null || !Publish()) return;
        Publish = null; Abort = null;
        Destroy(this);
    }
}
