using System;
using System.Reflection;

namespace Clerin.UnityRemoteControl
{
    /// <summary>
    /// Responsibility: read numeric counters from WebRTC stats objects safely via reflection.
    /// Inputs: stats object instance and member name.
    /// Outputs: normalized unsigned counter value.
    /// Threading: stateless pure helper.
    /// Failure handling: returns false on missing/invalid members.
    /// </summary>
    internal static class WebRtcStatsValueReader
    {
        public static bool TryReadUnsignedCounter(object source, string memberName, out ulong value)
        {
            value = 0ul;
            if (source == null || string.IsNullOrWhiteSpace(memberName))
            {
                return false;
            }

            try
            {
                const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.IgnoreCase;
                var type = source.GetType();
                object rawValue = null;

                var prop = type.GetProperty(memberName, flags);
                if (prop != null)
                {
                    rawValue = prop.GetValue(source);
                }
                else
                {
                    var field = type.GetField(memberName, flags);
                    if (field != null)
                    {
                        rawValue = field.GetValue(source);
                    }
                }

                if (rawValue == null)
                {
                    return false;
                }

                switch (rawValue)
                {
                    case byte byteValue:
                        value = byteValue;
                        return true;
                    case sbyte sbyteValue when sbyteValue >= 0:
                        value = (ulong)sbyteValue;
                        return true;
                    case short shortValue when shortValue >= 0:
                        value = (ulong)shortValue;
                        return true;
                    case ushort ushortValue:
                        value = ushortValue;
                        return true;
                    case int intValue when intValue >= 0:
                        value = (ulong)intValue;
                        return true;
                    case uint uintValue:
                        value = uintValue;
                        return true;
                    case long longValue when longValue >= 0:
                        value = (ulong)longValue;
                        return true;
                    case ulong ulongValue:
                        value = ulongValue;
                        return true;
                    case float floatValue when floatValue >= 0f:
                        value = (ulong)floatValue;
                        return true;
                    case double doubleValue when doubleValue >= 0d:
                        value = (ulong)doubleValue;
                        return true;
                    default:
                        return ulong.TryParse(rawValue.ToString(), out value);
                }
            }
            catch
            {
                return false;
            }
        }
    }
}
