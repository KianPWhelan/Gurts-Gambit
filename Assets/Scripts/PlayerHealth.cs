using System.Reflection;
using UnityEngine;
using UnityEngine.UI;

public class PlayerHealth : MonoBehaviour
{
    public int maxHealth = 3;
    public int currentHealth;

    public float invulnerabilityDuration = 1f;
    public float invulnerabilityTimer;

    public ImageFileMachine healthDisplay;
    public Sprite[] healthSprites;

    public void Start()
    {
        currentHealth = maxHealth;
        // UpdateHealthUI;
    }

    public void Update()
    {
        if (invulnerabilityTimer > 0f)
        {
            invulnerabilityTimer -= Time.deltaTime;
        }
    }

    public void TakeDamage(int damageAmount = 1)
    {
        // I need this to switch between the different health art.
        if (invulnerabilityTimer > 0f || currentHealth <= 0)
        {
            return;
        }

        currentHealth = Mathf.Clamp(currentHealth - damageAmount, 0, maxHealth);
        invulnerabilityTimer = invulnerabilityDuration;

        if (currentHealth <= 0)
        {
            Die();
        }
    }

    // public void UpdateHealthUI()
    // {
    //     if (healthSprites.Length > currentHealth)
    //     {
    //         healthDisplay.sprite = healthSprites[currentHealth];
    //     }
    // }

    public void Die()
    {
        // Will play the game over animation one day.
        gameObject.SetActive(false);
    }
}
