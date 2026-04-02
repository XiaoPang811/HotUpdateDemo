using System;
using System.Linq;
using System.Reflection;
using UnityEngine;

public class HotUpdateBootstrap : MonoBehaviour
{
    [SerializeField] private string hotUpdateAssemblyName = "HotUpdate";
    [SerializeField] private string entryTypeName = "HotUpdate.HotUpdateEntry";
    [SerializeField] private string entryMethodName = "Hello";

    private void Start()
    {
        var asm = AppDomain.CurrentDomain.GetAssemblies()
            .FirstOrDefault(a => string.Equals(a.GetName().Name, hotUpdateAssemblyName, StringComparison.Ordinal));
        if (asm == null)
        {
            Debug.LogError($"HotUpdate assembly not found: {hotUpdateAssemblyName}");
            return;
        }

        var type = asm.GetType(entryTypeName, false);
        if (type == null)
        {
            Debug.LogError($"HotUpdate entry type not found: {entryTypeName}");
            return;
        }

        var method = type.GetMethod(entryMethodName, BindingFlags.Public | BindingFlags.Static);
        if (method == null)
        {
            Debug.LogError($"HotUpdate entry method not found: {entryMethodName}");
            return;
        }

        var result = method.Invoke(null, null);
        Debug.Log($"HotUpdate call result: {result}");
    }
}
