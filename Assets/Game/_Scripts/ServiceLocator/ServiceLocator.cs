using System;
using System.Collections.Generic;
using UnityEngine;

public class ServiceLocator : MonoBehaviour
{
    public static ServiceLocator Instance { get; private set; }
    private readonly Dictionary<Type, IService> _services = new();

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        DontDestroyOnLoad(gameObject);
    }

    public T Get<T>() where T : class, IService
    {
        Type key = typeof(T);
        if (!_services.TryGetValue(key, out IService service) ||
            service is UnityEngine.Object obj && obj == null)
        {
            Debug.LogError($"Service {key.Name} is not registered in {nameof(ServiceLocator)}.");
            throw new InvalidOperationException($"Service {key.Name} is not registered.");
        }
        return (T)service;
    }

    public void Register<T>(T service, bool isInited = false) where T : class, IService
    {
        if (service == null || service is UnityEngine.Object obj && obj == null)
        {
            Debug.LogError("Cannot register a null service.");
            return;
        }

        Type key = typeof(T);
        if (_services.TryGetValue(key, out IService old))
        {
            if (old is UnityEngine.Object oldObj && oldObj == null)
                _services.Remove(key);
            else
            {
                Debug.LogError($"Service {key.Name} is already registered.");
                return;
            }
        }

        if (!isInited) service.Init();
        _services.Add(key, service);
    }

    // Не уничтожает GameObjects: новая сцена уже управляет их жизненным циклом.
    public void Forget<T>(T expected = null) where T : class, IService
    {
        Type key = typeof(T);
        if (expected == null ||
            _services.TryGetValue(key, out IService service) && ReferenceEquals(service, expected))
            _services.Remove(key);
    }

    public void Unregister<T>() where T : class, IService
    {
        Type key = typeof(T);
        if (!_services.TryGetValue(key, out IService service))
        {
            Debug.LogError($"Service {key.Name} is not registered.");
            return;
        }

        _services.Remove(key);
        if (service is MonoBehaviour behaviour && behaviour != null)
            Destroy(behaviour.gameObject);
    }

    private void OnDestroy()
    {
        if (Instance == this)
            Instance = null;
    }
}
