using Basis.Scripts.Weather;
using UnityEngine;

namespace Basis.Shims
{
	public static class BasisWeatherShim
	{
		public static float WindSpeed => BasisWeather.IsActive ? BasisWeather.WindSpeed : 0f;
		public static Vector3 WindDirection => BasisWeather.WindDirection;
		public static float Rain => BasisWeather.IsActive ? BasisWeather.Rain : 0f;
		public static void SetWeather(Vector3 windDirection, float windSpeed, float gust, float rain)
		{
			BasisWeather.Set(windDirection, windSpeed, gust, rain);
		}
		public static void ClearWeather()
		{
			BasisWeather.Clear();
		}
	}
}
