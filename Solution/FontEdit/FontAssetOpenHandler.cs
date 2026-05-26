using System.IO;
using UnityEditor;
using UnityEditor.Callbacks;
using UnityEngine;

namespace FontEdit
{
	/// <summary>
	/// Opens imported font assets in FontEdit instead of delegating to an external font application.
	/// </summary>
	public static class FontAssetOpenHandler
	{
		[OnOpenAsset(OnOpenAssetAttributeMode.Validate)]
		public static bool CanOpenAsset(int instanceID)
		{
			if (!FontEditSettings.HandleAssetOpen)
			{
				return false;
			}
			return IsFontAsset(instanceID);
		}

		[OnOpenAsset]
		public static bool OnOpenAsset(int instanceID, int line)
		{
			var font = GetFontAsset(instanceID);
			if (font == null)
				return false;

			Selection.activeObject = font;
			FontEditWindow.OpenWindow();
			return true;
		}

		private static Font GetFontAsset(int instanceID)
		{
#pragma warning disable 618
			return IsFontAsset(instanceID) ?
				EditorUtility.InstanceIDToObject(instanceID) as Font : null;
#pragma warning restore 618
		}

		private static bool IsFontAsset(int instanceID)
		{
#pragma warning disable 618
			var path = AssetDatabase.GetAssetPath(instanceID);
#pragma warning restore 618
			var ext = Path.GetExtension(path)?.ToLowerInvariant();
			return (ext == ".ttf" || ext == ".otf") &&
				AssetDatabase.GetMainAssetTypeAtPath(path) == typeof(Font);
		}
	}
}
