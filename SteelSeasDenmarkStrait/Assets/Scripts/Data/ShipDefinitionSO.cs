using UnityEngine;
namespace SteelSeas.Data
{
    [CreateAssetMenu(fileName="ShipDefinition",menuName="SteelSeas/Ship Definition")]
    public class ShipDefinitionSO : ScriptableObject
    {
        public ShipSpec spec = new ShipSpec();
    }
}
