using UnityEditor;
using UnityEngine;

namespace FontEdit
{
	public partial class FontEditWindow
	{
		[SerializeField] protected string testString;
		[SerializeField] protected Vector2 testOffset = new Vector2(30f, 30f);
		[SerializeField] protected Vector2 vertOffset = new Vector2(100f, 200f);
		private bool dragTest, dragVert;

		static Rect VertToUi(Rect vert, Vector2 origin)
		{
			return new Rect(vert.x + origin.x, -vert.y + origin.y, vert.width, -vert.height);
		}

		static Rect UiToVert(Rect ui, Vector2 origin)
		{
			return new Rect(ui.x - origin.x, -(ui.y - origin.y), ui.width, -ui.height);
		}

		static Rect RotateUiRect(Rect vert)
		{
			return new Rect(vert.x + vert.width, vert.y + vert.height, vert.height, -vert.width);
		}

		Material GetGlyphMaterial()
		{
			if (glyphMaterial == null)
			{
				var shader = Shader.Find("Hidden/Internal-GUITexture") ?? Shader.Find("Unlit/Transparent");
				if (shader == null)
					return null;
				glyphMaterial = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
			}
			return glyphMaterial;
		}

		bool DrawFontCharQuad(Rect rect, FontCharacter fc)
		{
			if (Event.current.type != EventType.Repaint)
				return true;

			var material = GetGlyphMaterial();
			if (material == null)
				return false;

			material.mainTexture = Texture;
			material.SetPass(0);

			rect = Normalize(rect);
			GL.PushMatrix();
			GL.LoadPixelMatrix(0f, position.width, position.height, 0f);
			GL.Begin(GL.TRIANGLES);
			GL.Color(GUI.color);
			GL.TexCoord2(fc.uvTopLeft.x, fc.uvTopLeft.y);
			GL.Vertex3(rect.xMin, rect.yMin, 0f);
			GL.TexCoord2(fc.uvTopRight.x, fc.uvTopRight.y);
			GL.Vertex3(rect.xMax, rect.yMin, 0f);
			GL.TexCoord2(fc.uvBottomRight.x, fc.uvBottomRight.y);
			GL.Vertex3(rect.xMax, rect.yMax, 0f);
			GL.TexCoord2(fc.uvTopLeft.x, fc.uvTopLeft.y);
			GL.Vertex3(rect.xMin, rect.yMin, 0f);
			GL.TexCoord2(fc.uvBottomRight.x, fc.uvBottomRight.y);
			GL.Vertex3(rect.xMax, rect.yMax, 0f);
			GL.TexCoord2(fc.uvBottomLeft.x, fc.uvBottomLeft.y);
			GL.Vertex3(rect.xMin, rect.yMax, 0f);
			GL.End();
			GL.PopMatrix();
			return true;
		}

		static Rect GetFallbackTexCoords(FontCharacter fc)
		{
			var uv = Normalize(fc.uv);
			return new Rect(uv.xMin, uv.yMax, uv.width, -uv.height);
		}

		// Draws a single character (with correct vert)
		Rect DrawFontChar(FontCharacter fc, Vector2 origin)
		{
			var vert = VertToUi(fc.vert, origin);
			if (!DrawFontCharQuad(vert, fc))
			{
				var texCoords = GetFallbackTexCoords(fc);
				var oldMatrix = GUI.matrix;
				if (fc.rotated)
				{
					var rv = RotateUiRect(vert);
					GUIUtility.RotateAroundPivot(-90f, rv.min);
					GUI.DrawTextureWithTexCoords(Normalize(rv), Texture, texCoords);
					GUI.matrix = oldMatrix;
				}
				else
				{
					GUI.DrawTextureWithTexCoords(Normalize(vert), Texture, texCoords);
				}
			}
			return vert;
		}

		// Draws the handle used to position the vert editor(s)
		Vector2 DrawOriginHandle(Vector2 position, ref bool isDragging)
		{
			const float size = 8f;
			var r = Normalize(new Rect(position.x, position.y, -size, size));
			GUI.DrawTexture(r, originHandle);
			EditorGUIUtility.AddCursorRect(r, MouseCursor.MoveArrow);
			switch (Event.current.type)
			{
				case EventType.MouseDrag:
					if(isDragging)
						return Event.current.delta;
					break;
				case EventType.MouseUp:
					isDragging = false;
					break;
				case EventType.MouseDown:
					if (r.Contains(Event.current.mousePosition))
						isDragging = true;
					break;
			}
			return Vector2.zero;
		}

		void DrawVertSelection(Vector2 origin, FontCharacter fc, bool highlight)
		{
			GUI.DrawTexture(new Rect(origin.x, origin.y, axisWidth, -GetAscent()), axisY);
			GUI.DrawTexture(new Rect(origin.x, origin.y, fc.advance, axisWidth), axisX);
			if (highlight)
				GUI.DrawTexture(Normalize(VertToUi(fc.vert, origin)), selection);
		}

		// Draws the vert editor at the given position, returning true if there were changes
		bool DrawVertEditor(Vector2 origin, ref FontCharacter fc)
		{
			var vert = DrawFontChar(fc, origin);
			DrawVertSelection(origin, fc, false);
			DrawHandles(ref vert, ref dragging);
			if (dragging != GrabCorner.None)
			{
				fc.vert = UiToVert(vert, origin);
				changed = true;
				return true;
			}
			return false;
		}

		void DrawVertPanel()
		{
			// User input for test string
			var strRect = new Rect(WindowRect.x, WindowRect.y, WindowRect.width, 16f);
			testString = EditorGUI.TextField(strRect, testString);
			(new SerializedObject(this)).ApplyModifiedProperties();
			var hasDrawnVert = false;
			var origin = WindowRect.position + (Vector2.up*GetAscent());
			int? newChar = null;
			var error = GetAscent() <= 1;
	if (!string.IsNullOrEmpty(testString))
			{
				testOffset += DrawOriginHandle(WindowRect.position + testOffset, ref dragTest);
				var tOrigin = origin + testOffset;
				foreach (var c in testString)
				{
					// Get the character data..
					var fc = default(FontCharacter);
					int i;
					for(i = 0; i < chars.Length; i++)
						if (chars[i].index == c)
						{
							fc = chars[i];
							break;
						}
					// Skip non-existant characters (maybe add something else in here)
					if (fc.index <= 0)
						continue;
					// Draw the vert editor if the character matches the selection
					if (!hasDrawnVert && fc.index == selectedChar)
					{
						error |= fc.advance <= 1;
						if (DrawVertEditor(tOrigin, ref fc))
							chars[i] = fc;
						hasDrawnVert = true;
					} else
					{
						var r = DrawFontChar(fc, tOrigin);
						// Let the user click on test characters to edit them
						if (fc.index != selectedChar && r.Contains(Event.current.mousePosition, true))
						{
							DrawVertSelection(tOrigin, fc, true);
							if (Event.current.type == EventType.MouseDown)
								newChar = fc.index;
						}
					}
					// Advance the cursor
					tOrigin.x += fc.advance * GetKerning();
				}
			}
			// If no character matched the test string, draw the vert editor seperately
			var idx = GetSelectionIndex();
			if (!hasDrawnVert && idx >= 0)
			{
				origin += vertOffset;
				vertOffset += DrawOriginHandle(origin, ref dragVert);
				var fc = chars[idx];
				error |= fc.advance <= 0;
				if (DrawVertEditor(origin, ref fc))
					chars[idx] = fc;
			}
			// Show an error message if the axes won't be drawn
			if(error)
				EditorGUI.LabelField(
					new Rect(strRect.x, strRect.y + 20f, strRect.width, strRect.height * 3f),
					"The current ascent and/or advance values are very small, which may cause the axes to be invisible",
					EditorStyles.wordWrappedLabel);
			// Change the selected character if we clicked
			if (newChar.HasValue)
				selectedChar = newChar.Value;
		}
	}
}
