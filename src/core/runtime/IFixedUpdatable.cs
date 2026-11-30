namespace ProbablyOverhaul.Runtime;

/// <summary>Called synchronously by the logical holder, with elapsed game seconds.</summary>
public interface IFixedUpdatable
{
    void OnFixedUpdate(double elapsedSeconds);
}
