#if NETFRAMEWORK
namespace System.Runtime.CompilerServices
{
    internal sealed class IsExternalInit {}
}
namespace TideBar
{
    internal static class Classic
    {
        internal static bool Contains(this string s,string text,StringComparison mode)=>s.IndexOf(text,mode)>=0;
        internal static void Deconstruct<K,V>(this KeyValuePair<K,V> pair,out K k,out V v){k=pair.Key;v=pair.Value;}
        internal static V GetValueOrDefault<K,V>(this Dictionary<K,V> d,K k,V fallback=default!)=>d.TryGetValue(k,out var v)?v:fallback;
        internal static bool TryAdd<K,V>(this Dictionary<K,V> d,K k,V v)
        {
            if(d.ContainsKey(k))return false;
            d.Add(k,v);return true;
        }
        internal static bool Remove<K,V>(this Dictionary<K,V> d,K k,out V v)=>d.TryGetValue(k,out v)&&d.Remove(k);
        internal static IEnumerable<T> DistinctBy<T,K>(this IEnumerable<T> source,Func<T,K> select,IEqualityComparer<K> cmp)
        {
            var seen=new HashSet<K>(cmp);
            return source.Where(x=>seen.Add(select(x)));
        }
        internal static async Task<T> WaitAsync<T>(this Task<T> task,TimeSpan timeout)
        {
            if(await Task.WhenAny(task,Task.Delay(timeout)).ConfigureAwait(false)!=task)throw new TimeoutException();
            return await task.ConfigureAwait(false);
        }
    }
}
#endif
