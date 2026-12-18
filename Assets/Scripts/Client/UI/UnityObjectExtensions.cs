using UnityEngine;

/// <summary>
/// Safe Unity-null component helpers.
/// Never use C# null-coalescing (GetComponent&lt;T&gt;() ?? AddComponent&lt;T&gt;()) on UnityEngine.Object:
/// in the Unity Editor, missing components return a non-null fake-null wrapper that bypasses '??'
/// and throws MissingComponentException.
/// </summary>
public static class UnityObjectExtensions
{
    public static T GetOrAddComponent<T>(this GameObject go) where T : Component
    {
        if (go == null) return null;
        var comp = go.GetComponent<T>();
        if (comp == null)
            comp = go.AddComponent<T>();
        return comp;
    }

    public static T GetOrAddComponent<T>(this Component component) where T : Component
    {
        if (component == null) return null;
        return component.gameObject.GetOrAddComponent<T>();
    }
}
