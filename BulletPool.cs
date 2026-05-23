using System.Collections.Generic;
using UnityEngine;

public class BulletPool : MonoBehaviour
{
    public static BulletPool Instance { get; private set; }
    
    [System.Serializable]
    public class Pool
    {
        public GameObject prefab;
        public int size;
        public int type; // bullet type
    }
    
    public List<Pool> pools;
    private Dictionary<int, Queue<GameObject>> poolDictionary;
    private Dictionary<GameObject, bulletScript> bulletScriptCache;
    
    void Awake()
    {
        if (Instance == null)
        {
            Instance = this;
            DontDestroyOnLoad(gameObject);
        }
        else
        {
            Destroy(gameObject);
            return;
        }
        
        InitializePool();
    }
    
    void InitializePool()
    {
        poolDictionary = new Dictionary<int, Queue<GameObject>>();
        bulletScriptCache = new Dictionary<GameObject, bulletScript>();
        
        foreach (Pool pool in pools)
        {
            Queue<GameObject> objectPool = new Queue<GameObject>();
            
            for (int i = 0; i < pool.size; i++)
            {
                GameObject obj = Instantiate(pool.prefab);
                obj.SetActive(false);
                objectPool.Enqueue(obj);
                
                // Cache bulletScript component
                var bulletScriptComp = obj.GetComponent<bulletScript>();
                if (bulletScriptComp != null)
                {
                    bulletScriptCache[obj] = bulletScriptComp;
                }
            }
            
            poolDictionary.Add(pool.type, objectPool);
        }
    }
    
    public GameObject GetBullet(int type, Vector3 position, Quaternion rotation)
    {
        if (!poolDictionary.ContainsKey(type))
        {
            Debug.LogWarning($"No pool for bullet type {type}");
            return null;
        }
        
        if (poolDictionary[type].Count == 0)
        {
            // Expand pool if empty
            ExpandPool(type, 10);
        }
        
        GameObject bullet = poolDictionary[type].Dequeue();
        bullet.SetActive(true);
        bullet.transform.position = position;
        bullet.transform.rotation = rotation;
        
        // Reset bullet state
        var bulletScriptComp = bulletScriptCache[bullet];
        if (bulletScriptComp != null)
        {
            bulletScriptComp.lifeTime = Time.time + bulletScriptComp.life;
            bulletScriptComp.seeable = true;
            bulletScriptComp.willHit = false;
            bulletScriptComp.nextHit = 0f;
            bulletScriptComp.state = bulletScript.BulletState.Flying; // pool bullets are always Flying

            // Re-add to BulletList
            if (!BulletList.bullets.Contains(bulletScriptComp))
            {
                BulletList.bullets.Add(bulletScriptComp);
            }
        }
        
        return bullet;
    }
    
    public void ReturnBullet(GameObject bullet, int type)
    {
        if (!poolDictionary.ContainsKey(type))
        {
            Debug.LogWarning($"No pool for bullet type {type}");
            return;
        }
        
        bullet.SetActive(false);
        
        // Remove from BulletList
        var bulletScriptComp = bulletScriptCache[bullet];
        if (bulletScriptComp != null && BulletList.bullets.Contains(bulletScriptComp))
        {
            BulletList.bullets.Remove(bulletScriptComp);
        }
        
        poolDictionary[type].Enqueue(bullet);
    }
    
    void ExpandPool(int type, int additionalSize)
    {
        Pool pool = pools.Find(p => p.type == type);
        if (pool == null) return;
        
        for (int i = 0; i < additionalSize; i++)
        {
            GameObject obj = Instantiate(pool.prefab);
            obj.SetActive(false);
            poolDictionary[type].Enqueue(obj);
            
            var bulletScriptComp = obj.GetComponent<bulletScript>();
            if (bulletScriptComp != null)
            {
                bulletScriptCache[obj] = bulletScriptComp;
            }
        }
    }
    
    // Helper method to return bullet by GameObject (finds type automatically)
    public void ReturnBullet(GameObject bullet)
    {
        var bulletScriptComp = bullet.GetComponent<bulletScript>();
        if (bulletScriptComp != null)
        {
            ReturnBullet(bullet, bulletScriptComp.typ);
        }
    }
    
    // Clean up all bullets (for scene changes)
    public void CleanupAllBullets()
    {
        foreach (var kvp in poolDictionary)
        {
            foreach (GameObject bullet in kvp.Value)
            {
                if (bullet != null)
                {
                    var bulletScriptComp = bulletScriptCache[bullet];
                    if (bulletScriptComp != null && BulletList.bullets.Contains(bulletScriptComp))
                    {
                        BulletList.bullets.Remove(bulletScriptComp);
                    }
                }
            }
        }
        BulletList.bullets.Clear();
    }
}