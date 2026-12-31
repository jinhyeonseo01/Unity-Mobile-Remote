using System;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;

namespace Clerin.UnityRemoteControl.Editor
{
    internal static class RemoteControlGameViewUtility
    {
        private const int MinResolution = 64;
        private const int MaxResolution = 8192;
        private const string SizeLabelPrefix = "Remote Device";
        private static readonly BindingFlags InstanceBinding = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        private static readonly BindingFlags StaticBinding = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        private static bool _reflectionCacheInitialized;
        private static Type _sizesType;
        private static Type _sizesSingletonType;
        private static Type _groupTypeEnum;
        private static Type _gameViewType;
        private static Type _gameViewSizeType;
        private static Type _gameViewSizeTypeEnum;
        private static PropertyInfo _sizesInstanceProperty;
        private static PropertyInfo _currentGroupTypeProperty;
        private static MethodInfo _getGroupMethod;
        private static MethodInfo _getBuiltinCountMethod;
        private static MethodInfo _getCustomCountMethod;
        private static MethodInfo _getGameViewSizeMethod;
        private static MethodInfo _addCustomSizeMethod;
        private static ConstructorInfo _gameViewSizeConstructor;
        private static PropertyInfo _selectedSizeIndexProperty;
        private static MethodInfo _sizeSelectionCallbackMethod;
        private static Type _cachedGameViewSizeGroupType;
        private static Type _cachedGameViewSizeValueType;
        private static PropertyInfo _cachedGameViewSizeWidthProperty;
        private static PropertyInfo _cachedGameViewSizeHeightProperty;

        /// <summary>
        /// Ensures GameView uses a custom fixed-resolution entry that matches the active remote device.
        /// </summary>
        public static bool TryApplyRemoteDeviceResolution(int width, int height, out string status)
        {
            width = Mathf.Clamp(width, MinResolution, MaxResolution);
            height = Mathf.Clamp(height, MinResolution, MaxResolution);

            if (width <= 0 || height <= 0)
            {
                status = "invalid_resolution";
                return false;
            }

            try
            {
                var group = ResolveGameViewSizeGroup();
                if (group == null)
                {
                    status = "gameview_group_unavailable";
                    return false;
                }

                var sizeIndex = FindGameViewSizeIndex(group, width, height);
                if (sizeIndex < 0)
                {
                    if (!TryAddCustomGameViewSize(group, width, height))
                    {
                        status = "custom_size_add_failed";
                        return false;
                    }

                    sizeIndex = FindGameViewSizeIndex(group, width, height);
                    if (sizeIndex < 0)
                    {
                        status = "custom_size_lookup_failed";
                        return false;
                    }
                }

                if (!TrySelectGameViewSize(sizeIndex))
                {
                    status = "gameview_select_failed";
                    return false;
                }

                status = $"applied:{width}x{height}";
                return true;
            }
            catch (Exception ex)
            {
                status = $"gameview_apply_exception:{ex.Message}";
                return false;
            }
        }

        private static object ResolveGameViewSizeGroup()
        {
            EnsureReflectionCache();
            if (_sizesType == null || _sizesSingletonType == null || _sizesInstanceProperty == null || _getGroupMethod == null)
            {
                return null;
            }

            var instance = _sizesInstanceProperty.GetValue(null, null);
            if (instance == null)
            {
                return null;
            }

            var groupTypeValue = ResolveCurrentGroupTypeValue(instance);
            if (groupTypeValue == null)
            {
                return null;
            }

            return _getGroupMethod.Invoke(instance, new[] { groupTypeValue });
        }

        private static object ResolveCurrentGroupTypeValue(object sizesInstance)
        {
            if (_currentGroupTypeProperty != null)
            {
                var current = _currentGroupTypeProperty.GetValue(sizesInstance, null);
                if (current != null)
                {
                    return current;
                }
            }

            if (_groupTypeEnum == null)
            {
                return null;
            }

            var activeBuildTargetGroup = BuildPipeline.GetBuildTargetGroup(EditorUserBuildSettings.activeBuildTarget);
            var groupTypeName = activeBuildTargetGroup.ToString();
            if (Enum.GetNames(_groupTypeEnum).Any(name => string.Equals(name, groupTypeName, StringComparison.OrdinalIgnoreCase)))
            {
                return Enum.Parse(_groupTypeEnum, groupTypeName, true);
            }

            return Enum.Parse(_groupTypeEnum, "Standalone");
        }

        private static int FindGameViewSizeIndex(object group, int width, int height)
        {
            EnsureReflectionCache();
            EnsureGroupReflectionCache(group?.GetType());
            if (_getBuiltinCountMethod == null || _getCustomCountMethod == null || _getGameViewSizeMethod == null)
            {
                return -1;
            }

            var totalCount = Convert.ToInt32(_getBuiltinCountMethod.Invoke(group, null)) +
                             Convert.ToInt32(_getCustomCountMethod.Invoke(group, null));
            for (var index = 0; index < totalCount; index++)
            {
                var size = _getGameViewSizeMethod.Invoke(group, new object[] { index });
                if (size == null)
                {
                    continue;
                }

                var sizeType = size.GetType();
                EnsureGameViewSizeValueCache(sizeType);
                if (_cachedGameViewSizeWidthProperty == null || _cachedGameViewSizeHeightProperty == null)
                {
                    continue;
                }

                var currentWidth = Convert.ToInt32(_cachedGameViewSizeWidthProperty.GetValue(size, null));
                var currentHeight = Convert.ToInt32(_cachedGameViewSizeHeightProperty.GetValue(size, null));
                if (currentWidth == width && currentHeight == height)
                {
                    return index;
                }
            }

            return -1;
        }

        private static bool TryAddCustomGameViewSize(object group, int width, int height)
        {
            EnsureReflectionCache();
            EnsureGroupReflectionCache(group?.GetType());
            if (_gameViewSizeType == null || _gameViewSizeTypeEnum == null || _gameViewSizeConstructor == null || _addCustomSizeMethod == null)
            {
                return false;
            }

            var fixedResolutionEnum = Enum.Parse(_gameViewSizeTypeEnum, "FixedResolution");
            var label = $"{SizeLabelPrefix} {width}x{height}";
            var newSize = _gameViewSizeConstructor.Invoke(new object[] { fixedResolutionEnum, width, height, label });
            if (newSize == null)
            {
                return false;
            }

            _addCustomSizeMethod.Invoke(group, new[] { newSize });
            return true;
        }

        private static bool TrySelectGameViewSize(int index)
        {
            EnsureReflectionCache();
            if (_gameViewType == null)
            {
                return false;
            }

            var gameViewWindow = EditorWindow.GetWindow(_gameViewType);
            if (gameViewWindow == null)
            {
                return false;
            }

            if (_selectedSizeIndexProperty != null && _selectedSizeIndexProperty.CanWrite)
            {
                _selectedSizeIndexProperty.SetValue(gameViewWindow, index, null);
                gameViewWindow.Repaint();
                return true;
            }

            if (_sizeSelectionCallbackMethod != null)
            {
                _sizeSelectionCallbackMethod.Invoke(gameViewWindow, new object[] { index, null });
                gameViewWindow.Repaint();
                return true;
            }

            return false;
        }

        private static void EnsureReflectionCache()
        {
            if (_reflectionCacheInitialized)
            {
                return;
            }

            _reflectionCacheInitialized = true;
            var editorAssembly = typeof(EditorWindow).Assembly;
            _sizesType = editorAssembly.GetType("UnityEditor.GameViewSizes");
            _groupTypeEnum = editorAssembly.GetType("UnityEditor.GameViewSizeGroupType");
            _gameViewType = editorAssembly.GetType("UnityEditor.GameView");
            _gameViewSizeType = editorAssembly.GetType("UnityEditor.GameViewSize");
            _gameViewSizeTypeEnum = editorAssembly.GetType("UnityEditor.GameViewSizeType");

            if (_sizesType != null)
            {
                var scriptableSingletonType = editorAssembly.GetType("UnityEditor.ScriptableSingleton`1");
                _sizesSingletonType = scriptableSingletonType?.MakeGenericType(_sizesType);
                _sizesInstanceProperty = _sizesSingletonType?.GetProperty("instance", StaticBinding);
                _currentGroupTypeProperty = _sizesType.GetProperty("currentGroupType", InstanceBinding);
                _getGroupMethod = _sizesType.GetMethod("GetGroup", InstanceBinding);
            }

            if (_gameViewType != null)
            {
                _selectedSizeIndexProperty = _gameViewType.GetProperty("selectedSizeIndex", InstanceBinding);
                _sizeSelectionCallbackMethod = _gameViewType.GetMethod("SizeSelectionCallback", InstanceBinding);
            }

            if (_gameViewSizeType != null)
            {
                _gameViewSizeConstructor = _gameViewSizeType.GetConstructor(
                    InstanceBinding,
                    null,
                    new[] { _gameViewSizeTypeEnum, typeof(int), typeof(int), typeof(string) },
                    null);
            }
        }

        private static void EnsureGameViewSizeValueCache(Type sizeType)
        {
            if (_cachedGameViewSizeValueType == sizeType)
            {
                return;
            }

            _cachedGameViewSizeValueType = sizeType;
            _cachedGameViewSizeWidthProperty = sizeType?.GetProperty("width", InstanceBinding);
            _cachedGameViewSizeHeightProperty = sizeType?.GetProperty("height", InstanceBinding);
        }

        private static void EnsureGroupReflectionCache(Type groupType)
        {
            if (_cachedGameViewSizeGroupType == groupType)
            {
                return;
            }

            _cachedGameViewSizeGroupType = groupType;
            _getBuiltinCountMethod = groupType?.GetMethod("GetBuiltinCount", InstanceBinding);
            _getCustomCountMethod = groupType?.GetMethod("GetCustomCount", InstanceBinding);
            _getGameViewSizeMethod = groupType?.GetMethod("GetGameViewSize", InstanceBinding);
            _addCustomSizeMethod = groupType?.GetMethod("AddCustomSize", InstanceBinding);
        }
    }
}
