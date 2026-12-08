using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using ProbablyOverhaul.Runtime;

namespace ProbablyOverhaul.Validation;

internal static class OfflineBackgroundRunner
{
    [ModuleInitializer]
    internal static void Initialize() =>
        BackgroundWork.SetRunner(static work =>
        {
            _ = Task.Run(() => work(CancellationToken.None));
            return true;
        });
}
