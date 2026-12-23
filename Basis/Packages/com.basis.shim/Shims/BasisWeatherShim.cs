using Basis.Scripts.BasisSdk.Players;
using Basis.Scripts.Weather;
using UnityEngine;

namespace Basis.Shims
{
	public static class BasisWeatherShim
	{
		public static float WindSpeed => BasisWeather.IsActive ? BasisWeather.WindSpeed : 0f;
		public static Vector3 WindDirection => BasisWeather.WindDirection;
		public static float Gust => BasisWeather.IsActive ? BasisWeather.Gust : 0f;
		public static float Rain => BasisWeather.IsActive ? BasisWeather.Rain : 0f;
		public static void SetWeather(Vector3 windDirection, float windSpeed, float gust, float rain)
		{
			BasisWeather.Set(windDirection, windSpeed, gust, rain);
		}
		public static void ClearWeather()
		{
			BasisWeather.Clear();
		}
		public static void SetPlayerWeather(IBasisPlayer player, Vector3 windDirection, float windSpeed, float gust, float rain)
		{
			BasisWeather.SetPlayer(player, windDirection, windSpeed, gust, rain);
		}
		public static void ClearPlayerWeather(IBasisPlayer player)
		{
			BasisWeather.ClearPlayer(player);
		}
		public static float GetPlayerWindSpeed(IBasisPlayer player)
		{
			return BasisWeather.GetPlayer(player).WindSpeed;
		}
		public static Vector3 GetPlayerWindDirection(IBasisPlayer player)
		{
			return BasisWeather.GetPlayer(player).WindDirection;
		}
		public static float GetPlayerGust(IBasisPlayer player)
		{
			return BasisWeather.GetPlayer(player).Gust;
		}
		public static float GetPlayerRain(IBasisPlayer player)
		{
			return BasisWeather.GetPlayer(player).Rain;
		}
	}
}
