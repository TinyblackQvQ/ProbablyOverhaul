using System.Runtime.CompilerServices;
using System.Threading;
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
        Runtime.BackgroundWork.SetRunner(RunInBackground);
        content = new InstalledGameContent(Debug.LogException);
        try
        {
            ModHelper.Expose(modId, InstalledGameContent.ServiceKey, content);
            root = new GameObject("ProbablyOverhaul registration");
            Object.DontDestroyOnLoad(root);
            startup = root.AddComponent<ContentStartup>();
            startup.Begin = content.BeginLoad;
            startup.Abort = OnDisable;
            startup.Publish = content.BindActivation(StartHosting, StopHosting);
        }
        catch { OnDisable(); throw; }
    }

    private void StartHosting()
    {
        audio = root.AddComponent<ProbablyOverhaul.Audio.UnityAudioHost>();
        audio.Initialize(content.Framework.Results.Get(Content.BuiltInFlows.Audio));
        content.AudioSystem = audio.System;
        menu = root.AddComponent<InstalledRunMenu>();
        menu.StartHosting(content, audio.System);
        startup = null;
        Debug.Log("[ProbablyOverhaul] Framework content published.");
    }

    private void StopHosting()
    {
        try { menu?.StopHosting(); }
        finally
        {
            try { audio?.Shutdown(); }
            finally
            {
                menu = null;
                audio = null;
                if (content != null) content.AudioSystem = null;
            }
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private bool RunInBackground(System.Action<CancellationToken> work) =>
        ModHelper.RunInBackground(modId, work, onFinished: null);

    public void OnDisable()
    {
        if (content == null) { Runtime.BackgroundWork.SetRunner(null); return; }
        try
        {
            if (startup != null) { startup.Begin = null; startup.Publish = null; }
            try { content.Stop(); }
            finally { ModHelper.Expose(modId, InstalledGameContent.ServiceKey, null); }
        }
        finally
        {
            Runtime.BackgroundWork.SetRunner(null);
            if (root != null) Object.Destroy(root);
            root = null; startup = null; content = null;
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
        try { if (Publish == null || !Publish()) return; }
        catch { Abort?.Invoke(); throw; }
        Publish = null; Abort = null;
        Destroy(this);
    }
}
