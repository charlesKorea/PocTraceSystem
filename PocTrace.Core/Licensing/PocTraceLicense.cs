using System;
using System.Reflection;
using System.Runtime.Serialization;
using JLic;
using PocTrace.Core.Infrastructure;

namespace PocTrace.Core.Licensing
{
    /// <summary>
    /// PocTrace Viewer / Web / 철거 / 노즐이 같은 JLic.Core Verify 를 쓴다.
    /// 앱 코드는 PT. 기존 발급 목록의 AL 도 통과시킨다.
    /// </summary>
    public static class PocTraceLicense
    {
        public const string AppCode = "PT";
        public static readonly string[] AcceptedAppCodes = { "PT", "AL" };

        public static LicenseResult Current { get; private set; }

        /// <summary>test.lock 시연. 화면은 Nozzle Matching만 연다.</summary>
        public static bool DemoLockActive { get; private set; }

        public static LicenseResult Verify()
        {
            Current = LicenseApi.VerifyAnyApp(AcceptedAppCodes);
            return Current;
        }

        /// <summary>
        /// test.lock 시연. 라이선스 파일을 읽지 않는다.
        /// exe 옆의 구형 JLic.Core.dll에 DemoAdmin이 없어도 Admin 결과를 만든다.
        /// </summary>
        public static LicenseResult BeginDemoAdmin()
        {
            DemoLockActive = true;
            Current = CreateDemoAdmin();
            return Current;
        }

        private static LicenseResult CreateDemoAdmin()
        {
            MethodInfo demo = typeof(LicenseResult).GetMethod(
                "DemoAdmin",
                BindingFlags.Public | BindingFlags.Static);
            if (demo != null)
            {
                try
                {
                    var made = demo.Invoke(null, new object[] { "DEMO" }) as LicenseResult;
                    if (made != null && made.Success && made.HasGroup("Admin"))
                        return made;
                }
                catch (TargetInvocationException)
                {
                }
                catch (MissingMethodException)
                {
                }
            }

            var lic = (LicenseResult)FormatterServices.GetUninitializedObject(typeof(LicenseResult));
            SetProp(lic, "Success", true);
            SetProp(lic, "UserName", "DEMO");
            SetProp(lic, "Group", "Admin");
            SetProp(lic, "Apps", new[] { AppCode });
            SetProp(lic, "ExpireDate", null);
            SetProp(lic, "Error", "");
            try
            {
                SetProp(lic, "ErrorCode", LicenseErrorCode.None);
            }
            catch (MissingMethodException)
            {
            }
            if (!lic.Success || !lic.HasGroup("Admin"))
                throw new InvalidOperationException(
                    "test.lock은 찾았지만 시연 Admin을 만들지 못했습니다. exe 폴더의 JLic.Core.dll을 지우세요.");
            return lic;
        }

        private static void SetProp(object target, string name, object value)
        {
            PropertyInfo prop = target.GetType().GetProperty(name, BindingFlags.Public | BindingFlags.Instance);
            MethodInfo setter = prop == null ? null : prop.GetSetMethod(true);
            if (setter == null)
                throw new MissingMethodException(target.GetType().FullName, name);
            setter.Invoke(target, new[] { value });
        }

        public static LicenseResult VerifyAdmin()
        {
            LicenseResult lic = Verify();
            if (!lic.Success)
                return lic;
            if (!lic.HasGroup("Admin"))
            {
                Current = LicenseResult.Fail(LicenseErrorCode.AppDenied,
                    "PocTrace Admin은 Admin 권한만 사용할 수 있습니다.");
                return Current;
            }
            return lic;
        }

        public static bool IsPartner(LicenseResult lic)
        {
            return lic != null && lic.Success && lic.HasGroup("2차");
        }

        public static bool CanUseExtraTools(LicenseResult lic)
        {
            return lic != null && lic.Success && !IsPartner(lic);
        }

        public static object ClientView(LicenseResult lic)
        {
            if (lic == null || !lic.Success)
            {
                return new
                {
                    ok = false,
                    error = lic == null ? "라이선스가 없습니다." : lic.Error,
                    errorCode = lic == null ? LicenseErrorCode.FileMissing.ToString() : lic.ErrorCode.ToString(),
                    version = TraceAppVersion.Display()
                };
            }

            bool admin = lic.HasGroup("Admin");
            return new
            {
                ok = true,
                userName = lic.UserName,
                group = lic.Group,
                apps = lic.Apps,
                expireDate = lic.ExpireDate.HasValue ? lic.ExpireDate.Value.ToString("yyyy-MM-dd") : null,
                isAdmin = admin,
                canDemo = CanUseExtraTools(lic),
                canNozzle = CanUseExtraTools(lic),
                // 노즐 분석(Spare)·Digital Twin은 Admin 그룹만
                canSpare = admin,
                canTwin = admin,
                demoLock = DemoLockActive,
                version = TraceAppVersion.Display()
            };
        }
    }
}
