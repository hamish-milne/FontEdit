using UnityEngine;

namespace FontEdit
{
	[CreateAssetMenu(fileName = "FontEdit Settings", menuName = "FontEdit/Settings", order = 1)]
	public sealed class FontEditSettings : ScriptableObject
	{
		[SerializeField]
		private bool handleAssetOpen = true;
		public static bool HandleAssetOpen
		{
			get
			{
				if (Instance)
				{
					return Instance.handleAssetOpen;
				}
				return true;
			}
		}
		public static FontEditSettings Instance
		{
			get
			{
				var found = Resources.FindObjectsOfTypeAll<FontEditSettings>();
				if (found.Length == 0)
				{
					return null;
				}
				return found[0];
			}
		}
	}
}