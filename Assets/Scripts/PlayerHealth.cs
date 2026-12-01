using UnityEngine;
using UnityEngine.UI;
using UnityEngine.SceneManagement;
using System;

public class PlayerHealth : MonoBehaviour
{
    [Header("Health Settings")]
    [Min(1)] public int maxHealth = 3;
    [SerializeField] private int currentHealth;
    public Slider healthBarUI;

    public int CurrentHealth => currentHealth;
    public int MaxHealth => maxHealth;
    public bool IsDead { get; private set; }

    public event Action<int, int> HealthChanged;

    private void Awake()
    {
        maxHealth = Mathf.Max(1, maxHealth);
        currentHealth = Mathf.Clamp(currentHealth <= 0 ? maxHealth : currentHealth, 0, maxHealth);
        IsDead = currentHealth <= 0;
    }

    private void Start()
    {
        if (currentHealth <= 0 && !IsDead)
            currentHealth = maxHealth;

        UpdateHealthUI();
        HealthChanged?.Invoke(currentHealth, maxHealth);
    }

    public void TakeDamage(int amount)
    {
        if (IsDead || amount <= 0)
            return;

        PlayerDodge dodgeComponent = GetComponent<PlayerDodge>();
        if (dodgeComponent != null && dodgeComponent.isInvulnerable)
        {
            Debug.Log("DODGED! Attack phased right through you.");
            return;
        }

        float difficultyMultiplier = Mathf.Clamp(LastPawnSettingsMenu.DifficultyDamageMultiplier, 0.1f, 3f);
        int adjustedDamage = Mathf.Max(1, Mathf.RoundToInt(amount * difficultyMultiplier));
        currentHealth = Mathf.Max(0, currentHealth - adjustedDamage);
        UpdateHealthUI();
        HealthChanged?.Invoke(currentHealth, maxHealth);

        Debug.Log($"Player took {adjustedDamage} damage. Current HP: {currentHealth}/{maxHealth}");

        if (currentHealth <= 0)
            Die();
    }

    public void Heal(int amount)
    {
        if (IsDead || amount <= 0)
            return;

        int previous = currentHealth;
        currentHealth = Mathf.Min(maxHealth, currentHealth + amount);
        if (currentHealth != previous)
        {
            UpdateHealthUI();
            HealthChanged?.Invoke(currentHealth, maxHealth);
        }
    }

    public void SetMaxHealth(int value, bool refill)
    {
        maxHealth = Mathf.Max(1, value);
        currentHealth = refill ? maxHealth : Mathf.Clamp(currentHealth, 0, maxHealth);
        IsDead = currentHealth <= 0;
        UpdateHealthUI();
        HealthChanged?.Invoke(currentHealth, maxHealth);
    }

    private void UpdateHealthUI()
    {
        if (healthBarUI == null)
            return;

        healthBarUI.minValue = 0;
        healthBarUI.maxValue = maxHealth;
        healthBarUI.value = currentHealth;
    }

    private void Die()
    {
        if (IsDead)
            return;

        IsDead = true;
        Debug.Log("Player perished. Reloading scene...");
        SceneManager.LoadScene(SceneManager.GetActiveScene().name);
    }
}
