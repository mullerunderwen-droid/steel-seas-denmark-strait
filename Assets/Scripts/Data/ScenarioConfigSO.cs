using UnityEngine;
namespace SteelSeas.Data
{
    [CreateAssetMenu(fileName="ScenarioConfig",menuName="SteelSeas/Scenario Config")]
    public class ScenarioConfigSO : ScriptableObject
    {
        public string scenarioNameCN="丹麦海峡海战 (1941年5月24日)";
        public float turnSimDurationSeconds=20f;
        public float playbackTimeScale=4f;
        public float fixedSimStepSeconds=0.05f;
        public float maxBallisticExtensionSeconds=12f;
        public int maxRounds=30;
        public int defaultRandomSeed=19410524;
    }
}
