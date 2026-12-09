using System.Collections.Generic;
using Characters;
using Characters.Powers;
using UnityEngine;

public class GameAssetHolder : MonoBehaviour
{
    public static GameAssetHolder instance { get; private set; }

    [SerializeField] private List<Power> powerDataObjects = new();
    [SerializeField] private List<RoleDataObject> roleDataObjects = new();

    private void Awake()
    {
        if (instance != null && instance != this)
        {
            Destroy(gameObject);
            return;
        }
        instance = this;
        // Unity keeps only a root object across scenes: under a parent the call did nothing but log « DontDestroyOnLoad
        // only works for root GameObjects » (40 times in the playtest logs, 28/11 to 05/12). Same behaviour, no warning.
        if (transform.parent == null) DontDestroyOnLoad(gameObject);
        else Diagnostics.Logs.GameLog.Info("unity", "asset-holder.scene-only", "parent", transform.parent.name);
    }

    private void OnDestroy()
    {
        if (instance == this)
        {
            instance = null;
        }
    }

    public Power GetPowerDataObject(string _powerName)
    {
        var _powerDataObject = powerDataObjects.Find(_p => _p.powerName.ToString().ToLower() == _powerName.ToLower());
        if (_powerDataObject)
        {
            return _powerDataObject;
        }
        Debug.LogWarning($"Power '{_powerName}' not found.");
        return null;
    }
}
