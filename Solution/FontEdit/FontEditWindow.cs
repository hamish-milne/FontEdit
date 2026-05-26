using System;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEditor;

namespace FontEdit
{
	/// <summary>
	/// The FontEdit window mode
	/// </summary>
	public enum WindowMode
	{
		Texture,
		Screen,
	}

	/// <summary>
	/// How to display the UV rect in the inspector
	/// </summary>
	public enum DisplayUnit
	{
		Coords,
		Pixels,
	}

	/// <summary>
	/// The main FontEdit window
	/// </summary>
	public partial class FontEditWindow : EditorWindow
	{
		private const string DynamicFontMessage =
			"FontEdit cannot edit Dynamic fonts. Set Character to Unicode if you want to edit this font in FontEdit.";
		private const string DynamicFontPreviewText =
			"The quick brown fox jumps over the lazy dog.\n" +
			"ABCDEFGHIJKLMNOPQRSTUVWXYZ\n" +
			"abcdefghijklmnopqrstuvwxyz\n" +
			"0123456789";

		// =========================
		// ==== Window handling ====
		// =========================
		[MenuItem("Window/FontEdit")]
		public static void OpenWindow()
		{
			GetWindow();
		}

		public static FontEditWindow GetWindow()
		{
			return GetWindow<FontEditWindow>("FontEdit", true,
				AppDomain.CurrentDomain.GetAssemblies()
					.First(a => a.GetName().Name == "UnityEditor")
					.GetType("UnityEditor.SceneView"));
		}
		public static FontEditWindow Instance { get; private set; }

		// Nicer storage of font characters
		[Serializable]
		protected struct FontCharacter
		{
			public int index;
			public Rect uv, vert;
			public Vector2 uvBottomLeft, uvBottomRight, uvTopLeft, uvTopRight;
			public bool rotated;
			public float advance;
		}

		// ================
		// ==== Fields ====
		// ================
		[SerializeField] protected Font currentFont;
		[SerializeField] protected FontCharacter[] chars;
		/*[SerializeField]*/ protected bool showAll = true;
		[SerializeField] protected int selectedChar = -1;
		[SerializeField] protected WindowMode windowMode;
		[SerializeField] protected DisplayUnit displayUnit;
		[SerializeField] protected bool changed;

		[NonSerialized]
		private Texture2D selection, handles, axisX, axisY, originHandle;
		[NonSerialized]
		private Material glyphMaterial;
		private static readonly Color32 selectionColor = new Color32(45, 146, 250, 80);
		private const float margin = 10f;
		private const float axisWidth = 2f;

		// ====================
		// ==== Properties ====
		// ====================
		protected Rect WindowRect => new Rect(margin, margin,
			position.width - margin * 2f, position.height - margin * 2f);

		public bool HasChanges => changed;

		public bool CanEdit => currentFont != null && !IsDynamicFontAsset(currentFont);

		public WindowMode WindowMode
		{
			get { return windowMode; }
			set { windowMode = value; }
		}

		public Texture2D Texture => currentFont.material?.mainTexture as Texture2D;

		protected float Scale => Mathf.Min(WindowRect.width, WindowRect.height)
			/ Mathf.Max(Texture.width, Texture.height);

		protected Rect TextureRect => GetCenterRect(Texture.width * Scale, Texture.height * Scale);

		// ========================
		// ==== Common methods ====
		// ========================
		Rect GetCenterRect(float width, float height)
		{
			return new Rect(
				(WindowRect.xMin + WindowRect.xMax - width) / 2f,
				(WindowRect.yMin + WindowRect.yMax - height) / 2f,
				width, height);
		}

		static Rect Normalize(Rect r)
		{
			return new Rect(
				r.width >= 0f ? r.xMin : r.xMax,
				r.height >= 0f ? r.yMin : r.yMax,
				Mathf.Abs(r.width),
				Mathf.Abs(r.height));
		}

		static Rect GetUvBounds(Vector2 bottomLeft, Vector2 bottomRight, Vector2 topLeft, Vector2 topRight)
		{
			var xMin = Mathf.Min(bottomLeft.x, bottomRight.x, topLeft.x, topRight.x);
			var xMax = Mathf.Max(bottomLeft.x, bottomRight.x, topLeft.x, topRight.x);
			var yMin = Mathf.Min(bottomLeft.y, bottomRight.y, topLeft.y, topRight.y);
			var yMax = Mathf.Max(bottomLeft.y, bottomRight.y, topLeft.y, topRight.y);
			return Rect.MinMaxRect(xMin, yMin, xMax, yMax);
		}

		static bool IsUvRotated(Vector2 topLeft, Vector2 topRight)
		{
			var topEdge = topRight - topLeft;
			return Mathf.Abs(topEdge.x) < Mathf.Abs(topEdge.y);
		}

		static void SetUvRect(ref FontCharacter character, Rect uv)
		{
			uv = Normalize(uv);
			character.uv = uv;

			if (character.rotated)
			{
				character.uvBottomLeft = new Vector2(uv.xMax, uv.yMin);
				character.uvBottomRight = new Vector2(uv.xMax, uv.yMax);
				character.uvTopLeft = new Vector2(uv.xMin, uv.yMin);
				character.uvTopRight = new Vector2(uv.xMin, uv.yMax);
			}
			else
			{
				character.uvBottomLeft = new Vector2(uv.xMin, uv.yMin);
				character.uvBottomRight = new Vector2(uv.xMax, uv.yMin);
				character.uvTopLeft = new Vector2(uv.xMin, uv.yMax);
				character.uvTopRight = new Vector2(uv.xMax, uv.yMax);
			}
		}

		public void SyncSelectedUv()
		{
			var i = GetSelectionIndex();
			if (i < 0)
				return;
			var character = chars[i];
			SetUvRect(ref character, character.uv);
			chars[i] = character;
		}

		public int GetSelectionIndex()
		{
			if (chars != null)
				for(int i = 0; i < chars.Length; i++)
					if (chars[i].index == selectedChar)
						return i;
			return -1;
		}

		public static bool IsFontAsset(Font font)
		{
			var ext = Path.GetExtension(AssetDatabase.GetAssetPath(font))?.ToLowerInvariant();
			return ext == ".ttf" || ext == ".otf";
		}

		public static bool IsDynamicFontAsset(Font font)
		{
			if (!IsFontAsset(font))
				return false;

			var importer = AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(font)) as TrueTypeFontImporter;
			return importer != null && importer.fontTextureCase == FontTextureCase.Dynamic;
		}

		public void Touch()
		{
			if(currentFont != null)
				changed = true;
		}

		// =========================
		// ==== Font properties ====
		// =========================
		private SerializedProperty ascent, kerning;

		float GetAscent()
		{
			if (ascent == null || ascent.serializedObject.targetObject != currentFont)
				ascent = (new SerializedObject(currentFont)).FindProperty("m_Ascent");
	return ascent.floatValue;
		}

		float GetKerning()
		{
			if (kerning == null || kerning.serializedObject.targetObject != currentFont)
			{
				var sobj = new SerializedObject(currentFont);
				kerning = sobj.FindProperty("m_Kerning") ?? sobj.FindProperty("m_Tracking");
			}
			return kerning.floatValue;
		}

		// ============================
		// ==== Store and retrieve ====
		// ============================
		void GetCharacters()
		{
			Revert();
			if(currentFont != null)
			{
				var characterInfo = currentFont.characterInfo;
				chars = new FontCharacter[characterInfo.Length];
				for (int i = 0; i < chars.Length; i++)
				{
					var c = characterInfo[i];
					var uv = GetUvBounds(c.uvBottomLeft, c.uvBottomRight, c.uvTopLeft, c.uvTopRight);
					chars[i] = new FontCharacter
					{
						index = c.index,
						uv = uv,
						uvBottomLeft = c.uvBottomLeft,
						uvBottomRight = c.uvBottomRight,
						uvTopLeft = c.uvTopLeft,
						uvTopRight = c.uvTopRight,
						vert = new Rect(c.minX, c.minY, c.maxX - c.minX, c.maxY - c.minY),
						rotated = IsUvRotated(c.uvTopLeft, c.uvTopRight),
						advance = c.advance
					};
				}
			}
		}

		static CharacterInfo ToCharacterInfo(FontCharacter fc)
		{
			var vert = Normalize(fc.vert);
			return new CharacterInfo
			{
				index = fc.index,
				uvBottomLeft = fc.uvBottomLeft,
				uvBottomRight = fc.uvBottomRight,
				uvTopLeft = fc.uvTopLeft,
				uvTopRight = fc.uvTopRight,
				minX = Mathf.RoundToInt(vert.xMin),
				maxX = Mathf.RoundToInt(vert.xMax),
				minY = Mathf.RoundToInt(vert.yMin),
				maxY = Mathf.RoundToInt(vert.yMax),
				advance = Mathf.RoundToInt(fc.advance)
			};
		}

		public void Apply()
		{
			if (currentFont != null)
			{
				if (IsDynamicFontAsset(currentFont))
					return;

				var assetPath = AssetDatabase.GetAssetPath(currentFont);
				if (IsFontAsset(currentFont))
				{
					switch (EditorUtility.DisplayDialogComplex("FontEdit",
						"The selected font is an imported asset, so any changes you make " +
						"will be undone when you close Unity or re-import the asset. " +
						"Create an editable copy in the same folder?",
						"Yes", "Cancel", "No"))
					{
						case 0:
							var basePath = Path.GetDirectoryName(assetPath) + "/" +
								Path.GetFileNameWithoutExtension(assetPath) + "_copy";
							var i = 1;
							var path = basePath + ".fontsettings";
							while (File.Exists(path))
								path = basePath + (i++) + ".fontsettings";
							Selection.activeObject =
								((TrueTypeFontImporter) AssetImporter.GetAtPath(assetPath))
								.GenerateEditableFont(path);
							break;
						case 1:
							return;
					}
				}
				currentFont.characterInfo = chars.Select(ToCharacterInfo).ToArray();
				EditorUtility.SetDirty(currentFont);
				Revert();
			}
		}

		public void Revert()
		{
			chars = null;
			selectedRect = null;
			changed = false;
		}

		// ========================
		// ==== Add and remove ====
		// ========================
		public int AddSelected()
		{
			if (GetSelectionIndex() >= 0)
				throw new InvalidOperationException("Adding a character that already exists");
			var ret = chars.Length;
			Array.Resize(ref chars, ret + 1);
			var character = new FontCharacter
			{
				index = selectedChar,
				vert = new Rect(0f, 0f, 50f, 100f),
				advance = 50f
			};
			SetUvRect(ref character, new Rect(0.375f, 0.375f, 0.25f, 0.25f));
			chars[ret] = character;
			changed = true;
			return ret;
		}

		public void DeleteSelected()
		{
			var i = GetSelectionIndex();
			if (i < 0)
				throw new InvalidOperationException("Deleting a character that does not exist");
			var newArray = chars;
			var newLength = newArray.Length - 1;
			for (; i < newLength; i++)
				newArray[i] = newArray[i + 1];
			Array.Resize(ref newArray, newLength);
			chars = newArray;
			selectedChar = -1;
			changed = true;
		}

		// ==========================
		// ==== Texture creation ====
		// ==========================
		static void CreateColorPixel(Color c, out Texture2D tex)
		{
			tex = new Texture2D(1, 1);
			tex.SetPixel(0, 0, c);
			tex.wrapMode = TextureWrapMode.Repeat;
			tex.Apply();
		}

		void InitTextures()
		{
			if (selection == null)
				CreateColorPixel(selectionColor, out selection);
			if (handles == null)
			{
				var hColor = selectionColor;
				hColor.a *= 2;
				CreateColorPixel(hColor, out handles);
			}
			if (axisX == null)
				CreateColorPixel(Color.red, out axisX);
			if (axisY == null)
				CreateColorPixel(Color.green, out axisY);
			if (originHandle == null)
				CreateColorPixel(Color.blue, out originHandle);
		}

		// =========================
		// ==== Message methods ====
		// =========================
		private void SelectionChanged()
		{
			// Specifically disallow multiple fonts to avoid confusion
			// (the basic inspector will still work, however)
			var newFont = Selection.objects.Length == 1 ? Selection.activeObject as Font : null;
			if (newFont != currentFont)
			{
				if (currentFont != null && changed)
				{
					if (EditorUtility.DisplayDialog("FontEdit",
						"Apply changes to " + currentFont.name + "?",
						"Yes", "No"))
						Apply();
				}
				currentFont = newFont;
				if (IsDynamicFontAsset(currentFont))
					Revert();
				else
					GetCharacters();
			}
		}

		protected virtual void OnEnable()
		{
			Instance = this;
		}

		protected virtual void OnDisable()
		{
			if (Instance == this)
				Instance = null;
			if (glyphMaterial != null)
			{
				DestroyImmediate(glyphMaterial);
				glyphMaterial = null;
			}
		}

		protected virtual void Update()
		{
			// This keeps the editor window responsive
			Repaint();
		}

		protected virtual void OnGUI()
		{
			// Use this rather than Selection.selectionChanged for compatibility
			SelectionChanged();
			InitTextures();
			var labelStyle = new GUIStyle(EditorStyles.boldLabel) {alignment = TextAnchor.MiddleCenter};

			if (currentFont == null)
			{
				EditorGUI.LabelField(WindowRect, "No font selected", labelStyle);
			}
			else if (IsDynamicFontAsset(currentFont))
			{
				DrawDynamicFontPreview();
			}
			else if(Texture == null)
			{
				EditorGUI.LabelField(WindowRect, "The selected font has no main texture", labelStyle);
			} else
			{
				if(chars == null && currentFont != null)
					GetCharacters();
				switch (WindowMode)
				{
					case WindowMode.Texture:
						DrawUvEditor();
						break;
					case WindowMode.Screen:
						DrawVertPanel();
						break;
				}
			}

			// For some reason the 'ascent' and 'kerning' properties get stuck..
			ascent = null;
			kerning = null;
		}

		private void DrawDynamicFontPreview()
		{
			currentFont.RequestCharactersInTexture(DynamicFontPreviewText, 32);

			var rect = WindowRect;
			var messageRect = new Rect(rect.x, rect.y, rect.width, 42f);
			EditorGUI.HelpBox(messageRect, DynamicFontMessage, MessageType.Info);

			var previewRect = new Rect(
				rect.x,
				messageRect.yMax + 16f,
				rect.width,
				Mathf.Max(0f, rect.height - messageRect.height - 16f));
			var previewStyle = new GUIStyle(EditorStyles.label)
			{
				alignment = TextAnchor.MiddleCenter,
				font = currentFont,
				fontSize = 32,
				wordWrap = true
			};
			EditorGUI.LabelField(previewRect, DynamicFontPreviewText, previewStyle);
		}
	}
}
