namespace LiveSplit.SubnauticaTracker.Memory
{
    internal sealed class MissingItems
    {
        public MissingItems(
            string gameName,
            string saveSlot,
            string[] blueprints,
            string[] databanks,
            string[] achievements,
            string[] pdas)
        {
            GameName = string.IsNullOrWhiteSpace(gameName) ? "Subnautica" : gameName;
            SaveSlot = saveSlot ?? string.Empty;
            Blueprints = blueprints;
            Databanks = databanks;
            Achievements = achievements;
            Pdas = pdas;
        }

        public string GameName { get; }
        public string SaveSlot { get; }
        public string[] Blueprints { get; }
        public string[] Databanks { get; }
        public string[] Achievements { get; }
        public string[] Pdas { get; }
    }
}
