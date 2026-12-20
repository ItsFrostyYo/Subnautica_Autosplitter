using LiveSplit.Model;
using LiveSplit.UI.Components;
using System;
using System.Reflection;
using UpdateManager;

namespace LiveSplit.SubnauticaMarco
{
    internal sealed class Factory : IComponentFactory, IUpdateable
    {
        public string ComponentName => "Subnautica Reset Macro";
        public string Description => "Memory-backed reset macro for Subnautica and Subnautica: Below Zero. Supports Subnautica 2018, 2021, 2023 and 2025, and Below Zero February 2019, August 2021 and October 2025. Explosion and spawn filtering remain Subnautica-only.";
        public ComponentCategory Category => ComponentCategory.Control;
        public string UpdateName => ComponentName;
        public string UpdateURL => "https://raw.githubusercontent.com/ItsFrostyYo/Subnautica_Autosplitter/LiveSplit.Subnautica/";
        public string XMLURL => UpdateURL + "Components/SubnauticaMarco.Updates.xml";
        public Version Version => Assembly.GetExecutingAssembly().GetName().Version;

        public IComponent Create(LiveSplitState state) => new Component(state);
    }
}
