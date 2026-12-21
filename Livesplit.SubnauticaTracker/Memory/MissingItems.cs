namespace LiveSplit.SubnauticaTracker.Memory
{
    internal sealed class MissingItems
    {
        public MissingItems(string gameName, string saveSlot, string[] blueprints, string[] databanks, string[] achievements)
        {
            GameName = string.IsNullOrWhiteSpace(gameName) ? "Subnautica" : gameName;
            SaveSlot = saveSlot ?? string.Empty;
            Blueprints = blueprints;
            Databanks = databanks;
            Achievements = achievements;
        }

        public string GameName { get; }
        public string SaveSlot { get; }
        public string[] Blueprints { get; }
        public string[] Databanks { get; }
        public string[] Achievements { get; }
    }
}
