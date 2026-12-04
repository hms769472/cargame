using UnityEngine;

/// <summary>
/// Tracks drift time and air time, converts them into score with a combo
/// multiplier, and awards an on-beat bonus when a stunt finishes near a beat.
/// </summary>
[DisallowMultipleComponent]
public class StuntTracker : MonoBehaviour
{
    public CarController car;
    public BeatSync beat;

    public int Score { get; private set; }
    public int Combo { get; private set; } = 1;
    public float DriftTime { get; private set; }
    public float AirTime { get; private set; }
    public string LastEvent { get; private set; } = "";
    public float LastEventTime { get; private set; } = -99f;
    public int BeatBonuses { get; private set; }

    float driftAccum;
    float airAccum;
    bool wasDrifting;
    bool wasAirborne;
    float sinceEvent;

    void Update()
    {
        if (car == null) return;

        // Drift tracking
        if (car.IsDrifting)
        {
            driftAccum += Time.deltaTime;
            Combo = Mathf.Clamp(1 + Mathf.FloorToInt(driftAccum / 1.5f), 1, 8);
        }
        else if (wasDrifting)
        {
            if (driftAccum > 0.35f)
                Award(driftAccum * 100f, "DRIFT");
            driftAccum = 0f;
        }
        wasDrifting = car.IsDrifting;

        // Air tracking
        if (car.IsAirborne)
        {
            airAccum += Time.deltaTime;
        }
        else if (wasAirborne)
        {
            if (airAccum > 0.25f)
                Award(airAccum * 150f, "AIR");
            airAccum = 0f;
        }
        wasAirborne = car.IsAirborne;

        DriftTime = driftAccum;
        AirTime = airAccum;

        // Combo decays if the player plays it safe
        if (!car.IsDrifting && !car.IsAirborne)
        {
            sinceEvent += Time.deltaTime;
            if (sinceEvent > 4f) Combo = 1;
        }
    }

    /// <summary>Add bonus points (coins, pickups, etc.) to the score.</summary>
    public void AddScore(int points)
    {
        if (points <= 0) return;
        Score += points;
    }

    /// <summary>Reward a close pass without contact.</summary>
    public void AddNearMiss(int points)
    {
        if (points <= 0) return;
        Score += points;
        LastEvent = "NEAR MISS  +" + points;
        LastEventTime = Time.time;
        sinceEvent = 0f;
    }

    void Award(float basePoints, string label)
    {
        int pts = Mathf.RoundToInt(basePoints * Combo);

        bool onBeat = beat != null && beat.BeatPhase < 0.15f;
        if (onBeat)
        {
            pts = Mathf.RoundToInt(pts * 1.5f);
            BeatBonuses++;
        }

        if (pts <= 0) return;
        Score += pts;
        LastEvent = onBeat ? "ON-BEAT " + label : label;
        LastEvent += "  +" + pts;
        LastEventTime = Time.time;
        sinceEvent = 0f;
    }
}