using System;
using UnityEngine;

[Serializable]
public class GuestNeed
{
    public GuestNeedType Type;
    public bool IsCompleted;
    public float CreatedAt;

    public GuestNeed(GuestNeedType type)
    {
        Type = type;
        IsCompleted = false;
        CreatedAt = Time.time;
    }
}
