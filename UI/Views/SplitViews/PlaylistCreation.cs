using BeatSaberMarkupLanguage.Attributes;
using BeatSaberMarkupLanguage.Components.Settings;
using BeatSaberMarkupLanguage.Parser;
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using TMPro;

namespace BetterSongSearch.UI.SplitViews {
	class PlaylistCreation {
		public static readonly PlaylistCreation instance = new PlaylistCreation();
		PlaylistCreation() { }

		[UIComponent("playlistSongsCountSlider")] readonly SliderSetting playlistSongsCountSlider = null;
		[UIComponent("playlistName")] readonly StringSetting playlistName = null;
		[UIComponent("resultText")] readonly TextMeshProUGUI resultText = null;

		[UIParams] readonly BSMLParserParams parserParams = null;

		[UIAction("#post-parse")]
		void Parsed() {
			playlistName.ModalKeyboard.ModalView._animateParentCanvas = false;
		}

		internal static string nameToUseOnNextOpen = "h";
		static bool clearExisting = true;
		static bool hightlightDiffs = false;

		public void Open() {
			if(IPA.Loader.PluginManager.GetPluginFromId("BeatSaberPlaylistsLib") == null) {
				resultText.text = "You dont have 'BeatSaberPlaylistsLib' installed which is required to create Playlists. You can get it in ModAssistant.";
				parserParams.EmitEvent("ShowResultModal");
				return;
			}

			if(nameToUseOnNextOpen != null) {
				playlistName.Text = nameToUseOnNextOpen;
				nameToUseOnNextOpen = null;
			}

			parserParams.EmitEvent("ShowModal");
		}

		void ShowResult(string text) {
			resultText.text = text;
			parserParams.EmitEvent("CloseModal");
			parserParams.EmitEvent("ShowResultModal");
		}

		static readonly IReadOnlyDictionary<SongDetailsCache.Structs.MapCharacteristic, string> songDetailsCharNames
			= Enum.GetValues(typeof(SongDetailsCache.Structs.MapCharacteristic))
			.Cast<SongDetailsCache.Structs.MapCharacteristic>()
			.ToDictionary(x => x, x => x.ToString());

		static readonly IReadOnlyDictionary<SongDetailsCache.Structs.MapDifficulty, string> songDetailsDiffNames
			= Enum.GetValues(typeof(SongDetailsCache.Structs.MapDifficulty))
			.Cast<SongDetailsCache.Structs.MapDifficulty>()
			.ToDictionary(x => x, x => x.ToString());

		// BeatSaberPlaylistsLib is an optional dependency and its 1.47 build is not available as a reference.
		// Call it through reflection so the mod can still load and work without it installed.
		static object GetPlaylistManager(Type playlistManagerType) =>
			playlistManagerType.GetProperty("DefaultManager", BindingFlags.Public | BindingFlags.Static)?.GetValue(null);

		static object InvokeExact(object target, Type type, string name, Type[] parameterTypes, params object[] args) {
			var method = type.GetMethod(name, BindingFlags.Public | BindingFlags.Instance, null, parameterTypes, null);
			if(method == null)
				throw new MissingMethodException(type.FullName, name);
			return method.Invoke(target, args);
		}

		void CreatePlaylist() {
			var fName = string.Concat(playlistName.Text.Split(Path.GetInvalidFileNameChars())).Trim();

			if(fName.Length == 0) {
				ShowResult("Your Playlist name is invalid");
				return;
			}

			try {
				var playlistManagerType = Type.GetType("BeatSaberPlaylistsLib.PlaylistManager, BeatSaberPlaylistsLib");
				var manager = playlistManagerType == null ? null : GetPlaylistManager(playlistManagerType);

				if(manager == null) {
					ShowResult("You dont have 'BeatSaberPlaylistsLib' installed which is required to create Playlists. You can get it in ModAssistant.");
					return;
				}

				var childManager = InvokeExact(manager, playlistManagerType, "CreateChildManager", new[] { typeof(string) }, "BetterSongSearch");

				var tryGetPlaylist = playlistManagerType.GetMethods(BindingFlags.Public | BindingFlags.Instance)
					.First(m => m.Name == "TryGetPlaylist" && m.GetParameters().Length == 2 && m.GetParameters()[1].ParameterType.IsByRef);
				var tryGetArgs = new object[] { fName, null };
				var found = (bool)tryGetPlaylist.Invoke(childManager, tryGetArgs);
				var playlist = found ? tryGetArgs[1] : null;

				if(playlist == null) {
					playlist = InvokeExact(childManager, playlistManagerType, "CreatePlaylist",
						new[] { typeof(string), typeof(string), typeof(string), typeof(string), typeof(string) },
						fName, playlistName.Text, "BetterSongSearch", "", "");
				}

				var playlistType = playlist.GetType();

				if(clearExisting)
					InvokeExact(playlist, playlistType, "Clear", Type.EmptyTypes);

				InvokeExact(playlist, playlistType, "SetCustomData", new[] { typeof(string), typeof(object) }, "BetterSongSearchFilter", FilterView.currentFilter.Serialize(Newtonsoft.Json.Formatting.None));
				InvokeExact(playlist, playlistType, "SetCustomData", new[] { typeof(string), typeof(object) }, "BetterSongSearchSearchTerm", BSSFlowCoordinator.songListView.songSearchInput.text);
				InvokeExact(playlist, playlistType, "SetCustomData", new[] { typeof(string), typeof(object) }, "BetterSongSearchSort", SongListController.selectedSortMode);

				var allowDuplicates = playlistType.GetProperty("AllowDuplicates", BindingFlags.Public | BindingFlags.Instance);
				allowDuplicates?.SetValue(playlist, true);

				// PlaylistLib duplicate check is O(n^2) - Not gud enough for batch-adding with thousands of entries, so we roll out own
				// PlaylistLib contains uppercase hashes, but in that case I dont have control over it and dont know if it might change
				var songsAlreadyInPlaylist = new HashSet<string>();
				foreach(var item in (IEnumerable)playlist) {
					var hash = item?.GetType().GetProperty("Hash", BindingFlags.Public | BindingFlags.Instance)?.GetValue(item) as string;
					if(hash != null)
						songsAlreadyInPlaylist.Add(hash.ToUpperInvariant());
				}

				var addMethod = playlistType.GetMethod("Add", BindingFlags.Public | BindingFlags.Instance, null, new[] { typeof(string), typeof(string), typeof(string), typeof(string) }, null);
				if(addMethod == null)
					throw new MissingMethodException(playlistType.FullName, "Add");

				int addedSongs = 0;

				for(var i = 0; i < SongListController.searchedSongsList.Count; i++) {
					if(addedSongs >= playlistSongsCountSlider.Value)
						break;

					var s = SongListController.searchedSongsList[i];

					// SongDetails returns uppercase hashes
					var uH = s.hash;

					if(songsAlreadyInPlaylist.Contains(uH))
						continue;

					var pls = addMethod.Invoke(playlist, new object[] { uH, s.detailsSong.songName, s.detailsSong.key, s.detailsSong.levelAuthorName });

					if(pls == null)
						continue;

					songsAlreadyInPlaylist.Add(uH);
					addedSongs++;

					if(!hightlightDiffs)
						continue;

					var addDifficulty = pls.GetType().GetMethod("AddDifficulty", BindingFlags.Public | BindingFlags.Instance, null, new[] { typeof(string), typeof(string) }, null);
					if(addDifficulty == null)
						continue;

					foreach(var x in s.diffs) {
						if(!x.passesFilter)
							continue;

						addDifficulty.Invoke(pls, new object[] {
							songDetailsCharNames[x.detailsDiff.characteristic],
							songDetailsDiffNames[x.detailsDiff.difficulty]
						});
					}
				}

				allowDuplicates?.SetValue(playlist, false);

				var storePlaylist = playlistManagerType.GetMethods(BindingFlags.Public | BindingFlags.Instance)
					.First(m => m.Name == "StorePlaylist" && m.GetParameters().Length == 2 && m.GetParameters()[1].ParameterType == typeof(bool));
				storePlaylist.Invoke(childManager, new object[] { playlist, true });
				InvokeExact(childManager, playlistManagerType, "RequestRefresh", new[] { typeof(string) }, "BetterSongSearch");

				var playlistCount = (int?)playlistType.GetProperty("Count", BindingFlags.Public | BindingFlags.Instance)?.GetValue(playlist) ?? addedSongs;

				ShowResult($"Added <b><color=#CCC>{addedSongs}</color></b> Songs to Playlist <b><color=#CCC>{playlistName.Text}</color></b> (Contains {playlistCount} now)");
			} catch(Exception ex) {
				ShowResult($"Playlist failed to Create: More details in log, {ex.GetType().Name}");
				Plugin.Log.Warn("Failed to create Playlist:");
				Plugin.Log.Warn(ex);
			}
		}
	}
}
