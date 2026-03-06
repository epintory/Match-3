using UnityEngine;

public abstract class Singleton<T> : MonoBehaviour where T : Singleton<T>
{
    private static T instance;

    //getter
    public static T Instance
    {
        get
        {
            if (instance == null)
            {
                Debug.LogError("No instance of " + typeof(T) + " exists in the scene.");
            }
            return instance;
        }
    }

    //create the reference in Awake()
    protected void Awake()
    {
        if (instance == null)
        {
            instance = this as T;
            Init();
        }
        else
        {
            Debug.LogWarning("An instance of " + typeof(T) + " already exists. Destroying the new one.");
            Destroy(gameObject);
        }
    }

    //destroy the reference in OnDestroy()
    protected void OnDestroy()
    {
        if (instance == this)
        {
            instance = null;
        }
    }

    // Init will replace the functionality of Awake()
    protected virtual void Init() { }
}
