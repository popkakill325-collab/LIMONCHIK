using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace NeonCity.Tests
{
    public sealed class BoxCityPlayModeTests
    {
        GameObject cityObject;
        GameObject playerObject;

        [TearDown]
        public void TearDown()
        {
            if (cityObject != null) Object.Destroy(cityObject);
            if (playerObject != null) Object.Destroy(playerObject);
        }

        [UnityTest]
        public IEnumerator CityGeneratesBoxes()
        {
            cityObject = new GameObject("City");
            CityGenerator city = cityObject.AddComponent<CityGenerator>();
            yield return null;

            Assert.IsTrue(city.IsGenerated, "Город должен сгенерироваться в Awake.");
            Assert.Greater(city.transform.childCount, 0);
            Assert.IsTrue(city.TryGetDistrictAt(Vector3.zero, out _));
        }

        [UnityTest]
        public IEnumerator TrafficSpawnsAndStaysOnRoads()
        {
            cityObject = new GameObject("City");
            CityGenerator city = cityObject.AddComponent<CityGenerator>();
            yield return null;

            playerObject = new GameObject("Player");
            playerObject.transform.position = city.PlayerSpawnPosition;

            TrafficSystem traffic = cityObject.AddComponent<TrafficSystem>();
            traffic.city = city;
            traffic.target = playerObject.transform;
            traffic.maxCars = 10;

            float elapsed = 0f;
            while (elapsed < 25f)
            {
                elapsed += Time.deltaTime;
                yield return null;
            }

            Assert.Greater(traffic.Cars.Count, 0, "Трафик должен появиться рядом с игроком.");

            float pitch = city.Pitch;
            float tolerance = city.HalfRoad + 0.2f;
            foreach (TrafficCar car in traffic.Cars)
            {
                float offX = Mathf.Abs(Mathf.Repeat(car.pos.x + pitch * 0.5f, pitch) - pitch * 0.5f);
                float offZ = Mathf.Abs(Mathf.Repeat(car.pos.y + pitch * 0.5f, pitch) - pitch * 0.5f);
                Assert.IsTrue(offX <= tolerance || offZ <= tolerance,
                    "Машина съехала с дороги: " + car.pos);
            }
        }
    }
}
