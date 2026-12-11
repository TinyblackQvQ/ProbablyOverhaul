namespace ProbablyOverhaul.Purifier;

/// <summary>An installed or available gutterflow press attachment on a purifier.</summary>
public interface IGutterflowPressSocket : IPurifierByproductAttachment
{
    bool TryInstall(int pressUnitValue);
}
