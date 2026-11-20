using System;
using System.Collections.Generic;
using System.Linq;
using Object = UnityEngine.Object;

namespace AssetLoader.Tests
{
    /// <summary>Addressables 대신 쓰는 소스. 로드는 테스트가 Complete/Fail 로 끝낸다.</summary>
    internal sealed class FakeAssetSource : IAssetSource
    {
        public sealed class Load
        {
            public object Key;
            public Action<Object, Exception> Completed;
            public bool Done;
            public int ReleaseCount;
        }

        public readonly List<Load> Loads = new();

        public int StartedCount(object key) => Loads.Count(l => Equals(l.Key, key));
        public int ReleasedCount(object key) => Loads.Where(l => Equals(l.Key, key)).Sum(l => l.ReleaseCount);
        public int TotalReleased => Loads.Sum(l => l.ReleaseCount);
        public IEnumerable<object> Pending => Loads.Where(l => !l.Done).Select(l => l.Key);

        object IAssetSource.Load<T>(object key, Action<Object, Exception> completed)
        {
            var load = new Load { Key = key, Completed = completed };
            Loads.Add(load);
            return load;
        }

        void IAssetSource.Release(object token) => ((Load)token).ReleaseCount++;

        /// <summary>key 의 아직 안 끝난 첫 로드를 성공시킨다.</summary>
        public void Complete(object key, Object asset) => Next(key).Completed(asset, null);

        public void Fail(object key) => Next(key).Completed(null, new InvalidOperationException($"fake fail {key}"));

        private Load Next(object key)
        {
            var load = Loads.First(l => Equals(l.Key, key) && !l.Done);
            load.Done = true;
            return load;
        }
    }
}
