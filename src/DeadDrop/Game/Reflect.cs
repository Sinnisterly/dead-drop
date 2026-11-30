using System;
using System.Reflection;

namespace DeadDrop
{
    // Private game fields and methods found through the target list, read and written safely.
    internal static class Reflect
    {
        public static object Get(string type, string field, object target)
        {
            var f = Features.Member(type, field) as FieldInfo;
            return f?.GetValue(target);
        }

        public static void Set(string type, string field, object target, object value)
        {
            var f = Features.Member(type, field) as FieldInfo;
            f?.SetValue(target, value);
        }

        public static object Call(string type, string method, object target, params object[] args)
        {
            var m = Features.Method(type, method);
            if (m == null) throw new MissingMethodException(type, method);
            try { return m.Invoke(target, args); }
            catch (TargetInvocationException ex) when (ex.InnerException != null) { throw ex.InnerException; }
        }

        public static object Property(string type, string property, object target)
        {
            var p = Features.Member(type, property) as PropertyInfo ?? throw new MissingMemberException(type, property);
            return p.GetValue(target);
        }

        public static void SetProperty(string type, string property, object target, object value)
        {
            var p = Features.Member(type, property) as PropertyInfo;
            p?.GetSetMethod(true)?.Invoke(target, new[] { value });
        }
    }
}
