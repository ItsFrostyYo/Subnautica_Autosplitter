using LiveSplit.UI.Components;
using System.Reflection;
using System.Runtime.InteropServices;

[assembly: AssemblyTitle("Subnautica Marco")]
[assembly: AssemblyDescription("Memory-backed reset macro for Subnautica and Subnautica: Below Zero. Supports Subnautica 2018, 2021, 2023 and 2025, and Below Zero February 2019, August 2021 and October 2025. Explosion and spawn filtering remain Subnautica-only.")]
[assembly: AssemblyCompany("No Company")]
[assembly: AssemblyProduct("LiveSplit.SubnauticaMarco")]
[assembly: AssemblyCopyright("Copyright © Kaleb Austin 2026")]

[assembly: ComVisible(false)]
[assembly: Guid("78d85933-4f75-42ef-9137-d32b7e9ca83c")]

[assembly: AssemblyVersion("4.0.0.0")]
[assembly: AssemblyFileVersion("4.0.0.0")]
[assembly: AssemblyInformationalVersion("4.0.0")]

[assembly: ComponentFactory(typeof(LiveSplit.SubnauticaMarco.Factory))]
