using System.Runtime.CompilerServices;

namespace CfdWorkbench.Analysis.LiveGpu;

/// <summary>
/// Registers <see cref="LiveGpuLbmSimulator"/> as the default <see cref="LiveGpuSimulatorFactory"/> provider
/// when <c>CfdWorkbench.Analysis</c> loads without modifying shared <c>LiveGpuContracts.cs</c>.
/// </summary>
internal static class LiveGpuModuleInitializer
{
#pragma warning disable CA2255
    [ModuleInitializer]
    internal static void Initialize()
    {
        LiveGpuSimulatorFactory.RegisterDefault(static opts => new LiveGpuLbmSimulator(opts));
    }
#pragma warning restore CA2255
}
