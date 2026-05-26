using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.Networking;

namespace FontEdit
{
	/// <summary>
	/// Gets unicode name strings for characters
	/// </summary>
	/// <remarks>
	/// The data is retrieved from the official unicode website and cached throughout the session,
	/// with a built-in fallback in case there is no internet connection available.
	/// </remarks>
	public class UnicodeName : ScriptableObject
	{
		private const string UnicodeDataUrl = "https://www.unicode.org/Public/UNIDATA/UnicodeData.txt";
		private const string EmbeddedUnicodeDataResource = "FontEdit.UnicodeData.txt";

		/// <summary>
		/// Represents the current status
		/// </summary>
		public enum Status
		{
			/// <summary>
			/// The download has not yet started. Call `Init`
			/// </summary>
			NotStarted,
			/// <summary>
			/// Currently downloading
			/// </summary>
			Downloading,
			/// <summary>
			/// An error occurred
			/// </summary>
			Error,
			/// <summary>
			/// `GetName` is ready to use
			/// </summary>
			Done,
		}

		private static string parseError;
		private static string downloadError;

		/// <summary>
		/// The current status of the download
		/// </summary>
		public static Status CurrentStatus
		{
			get
			{
				if(map != null)
					return Status.Done;
				if(!string.IsNullOrEmpty(parseError) || !string.IsNullOrEmpty(downloadError))
					return Status.Error;
				if(request == null)
					return Status.NotStarted;
				return Status.Downloading;
			}
		}

		/// <summary>
		/// The progress of the download from 0 to 1
		/// </summary>
		public static float DownloadProgress => requestOperation?.progress ?? 0f;

		/// <summary>
		/// A more detailed status message
		/// </summary>
		public static string StatusMessage
		{
			get
			{
				switch (CurrentStatus)
				{
				case Status.Done:
					return "Done.";
				case Status.NotStarted:
					return "Not started";
				case Status.Error:
					return "Error: " + (parseError ?? downloadError);
				case Status.Downloading:
					if (requestOperation != null && requestOperation.isDone)
						return "Parsing Unicode data";
					return "Downloading: " + Mathf.RoundToInt(DownloadProgress*100) + "%";
				}
				return "";
			}
		}

		private static UnityWebRequest request;

		private static UnityWebRequestAsyncOperation requestOperation;

		private static Dictionary<char, string> map;

		[Serializable]
		protected struct NamePair
		{
			public int character;
			public string name;
		}

		[SerializeField] protected NamePair[] storedNames;

		/// <summary>
		/// Call this before use, and after the download is complete (the safest is at each timestep)
		/// </summary>
		public static void Init()
		{
			if (map != null || !string.IsNullOrEmpty(parseError) || !string.IsNullOrEmpty(downloadError))
				return;

			if (TryLoadStoredNames())
				return;

			if (TryLoadEmbeddedUnicodeData())
				return;
			if (!string.IsNullOrEmpty(parseError))
				return;

			if (request == null)
			{
				StartDownload();
				return;
			}

			if (requestOperation == null || !requestOperation.isDone)
				return;

			if (request.result != UnityWebRequest.Result.Success)
			{
				downloadError = request.error;
				DisposeRequest();
				return;
			}

			try
			{
				ParseUnicodeData(request.downloadHandler.text);
			}
			catch (Exception e)
			{
				Debug.LogException(e);
				parseError = e.Message;
			}
			finally
			{
				DisposeRequest();
			}
		}

		private static bool TryLoadStoredNames()
		{
			var objects = Resources.FindObjectsOfTypeAll<UnicodeName>();
			if (objects.Length <= 0 || objects[0].storedNames == null || objects[0].storedNames.Length <= 0)
				return false;

			map = new Dictionary<char, string>();
			foreach (var pair in objects[0].storedNames)
				map[(char) pair.character] = pair.name;
			return true;
		}

		private static bool TryLoadEmbeddedUnicodeData()
		{
			try
			{
				var assembly = typeof(UnicodeName).Assembly;
				using (var stream = assembly.GetManifestResourceStream(EmbeddedUnicodeDataResource))
				{
					if (stream == null)
						return false;

					using (var reader = new StreamReader(stream))
						ParseUnicodeData(reader.ReadToEnd());
				}
				return true;
			}
			catch (Exception e)
			{
				Debug.LogException(e);
				parseError = e.Message;
				return false;
			}
		}

		private static void StartDownload()
		{
			try
			{
				request = UnityWebRequest.Get(UnicodeDataUrl);
				requestOperation = request.SendWebRequest();
			}
			catch (Exception e)
			{
				downloadError = e.Message;
				DisposeRequest();
			}
		}

		private static void DisposeRequest()
		{
			if (request != null)
				request.Dispose();
			request = null;
			requestOperation = null;
		}

		private static void ParseUnicodeData(string text)
		{
			var unicodedata = text.Split('\n');
			map = new Dictionary<char, string>(ushort.MaxValue);
			// Copied from https://stackoverflow.com/questions/208768
			for (var i = 0; i < unicodedata.Length; i++)
			{
				var line = unicodedata[i].Trim();
				if(string.IsNullOrEmpty(line))
					continue;
				var fields = line.Split(';');
				if (fields.Length < 2)
					throw new Exception("Parse error line " + i);
				var charCode = int.Parse(fields[0], NumberStyles.HexNumber);
				var charName = fields[1];
				if (charCode < 0 || charCode > 0xFFFF) continue;
				var isRange = charName.EndsWith(", First>");
				if (isRange) // Add all characters within a specified range
				{
					// Remove range indicator from name
					charName = charName.Replace(", First", string.Empty);
					fields = unicodedata[++i].Split(';');
					if (fields.Length < 2)
						throw new Exception("Parse error line " + i);
					var endCharCode = int.Parse(fields[0], NumberStyles.HexNumber);
					if (!fields[1].EndsWith(", Last>"))
						throw new Exception("Expected end-of-range indicator, line " + i);
					for (var codeInRange = charCode; codeInRange <= endCharCode; codeInRange++)
						map.Add((char)codeInRange, charName);
				}
				else
					map.Add((char)charCode, charName);
			}
			// Cache names for performance (and to save a bit of network traffic)
			var objects = Resources.FindObjectsOfTypeAll<UnicodeName>();
			var store = objects.Length > 0 ?
				objects[0] : CreateInstance<UnicodeName>();
			if (objects.Length == 0)
				store.hideFlags = HideFlags.HideAndDontSave;
			store.storedNames = map.Select(pair =>
				new NamePair {character = pair.Key, name = pair.Value}).ToArray();
		}

		/// <summary>
		/// Gets the full name for the given unicode character
		/// </summary>
		/// <param name="c"></param>
		/// <returns></returns>
		public static string GetName(char c)
		{
			if(map == null)
				throw new InvalidOperationException("Call Init first (or check for errors)");
			string ret;
			map.TryGetValue(c, out ret);
			return ret;
		}
	}
}
