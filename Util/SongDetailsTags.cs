using SongDetailsCache;
using System.Collections.Generic;
using System.Reflection;

namespace BetterSongSearch.Util {
	static class SongDetailsTags {
		static readonly PropertyInfo tagsProperty = typeof(SongDetails).GetProperty("tags", BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static);

		/*
		 * SongDetailsCache 1.4.0 expects ImmutableDictionary to come from an unsigned protobuf-net. The current
		 * protobuf-net is signed and only forwards that type, which the compiler doesnt accept (CS0012). At runtime
		 * its fine, so read the property without the compiler ever having to know its actual type.
		 */
		public static IReadOnlyDictionary<string, ulong> GetTags(this SongDetails songDetails) =>
			(IReadOnlyDictionary<string, ulong>)tagsProperty.GetValue(songDetails);
	}
}
