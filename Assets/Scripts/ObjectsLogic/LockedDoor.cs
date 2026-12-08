using System.Collections;
using System.Collections.Generic;
using TMPro;
using Unity.VisualScripting;
using UnityEngine;

public class LockedDoor : MonoBehaviour
{
    [SerializeField] KeyPickup keyPrefab;
    [SerializeField] List<KeyPickup> keysRequired = new List<KeyPickup>();
    [SerializeField] int numKeys = 1;
    [SerializeField] List<Transform> keySpawnPoints = new List<Transform>();
    private List<TextMeshPro> doorTextList = new List<TextMeshPro>();
    [SerializeField] private AudioClip clip;
    [SerializeField]
    [Range(0, 1f)] public float volume = 1f;

    private void Start()
    {
        foreach (TextMeshPro text in GetComponentsInChildren<TextMeshPro>())
        {
            doorTextList.Add(text);
            text.enabled = false;
            
        }
        for (int i = 0; i < numKeys; i++)
        {
            int randomIndex = Random.Range(0, keySpawnPoints.Count - 1);
            Vector3 spawnPoint = keySpawnPoints[randomIndex].position;
            keySpawnPoints.RemoveAt(randomIndex);
            Debug.Log(keySpawnPoints.Count);
            KeyPickup newKey = Instantiate(keyPrefab, Vector3.zero, Quaternion.identity);
            newKey.transform.position = spawnPoint;
            keysRequired.Add(newKey);
        }
    }

    private void showText(int keyCount)
    {
        foreach (TextMeshPro text in doorTextList) 
        {
            text.enabled = true;
            text.text = keyCount + " more keys needed";
        }
        StartCoroutine(HideText());
    }

    IEnumerator HideText()
    {
        yield return new WaitForSeconds(4f);
        foreach(TextMeshPro text in doorTextList) { text.enabled = false; }
    }

    private void OnTriggerEnter(Collider other)
    {
        int count = 0;
        if (other.tag == "Player")
        {

            for (int i = 0; i < keysRequired.Count; i++) 
            {
                if (keysRequired[i] == null) 
                {
                    count++;
                }
                   
            }
        }
        if (count >= keysRequired.Count) 
        {
            AudioSettingsManager.PlayClipAtPoint(clip, transform.position, volume, AudioMixerRoute.Channel.SFX);
            Destroy(gameObject);
        }
        else
        {
            showText(keysRequired.Count - count);
        }
    }
}
