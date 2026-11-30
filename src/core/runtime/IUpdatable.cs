namespace ProbablyOverhaul.Runtime;

/// <summary>Optional variable-step update on the runtime thread.</summary>
public interface IUpdatable
{
    void OnUpdate(double elapsedSeconds);
}

/// <summary>Optional late-frame update on the runtime thread.</summary>
public interface ILateUpdatable
{
    void OnLateUpdate(double elapsedSeconds);
}
