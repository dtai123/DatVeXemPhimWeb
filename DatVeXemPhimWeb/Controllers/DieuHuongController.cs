using System.Data.SqlClient;
using System.Linq;
using System.Web.Mvc;
using DatVeXemPhimWeb.Models;

namespace DatVeXemPhimWeb.Controllers
{
    public class DieuHuongController : Controller
    {
        [ChildActionOnly]
        [AllowAnonymous]
        public ActionResult Menu()
        {
            var vaiTro = 0;

            if (User.Identity.IsAuthenticated)
            {
                using (var db = new DatVeXemPhimEntities())
                {
                    vaiTro = db.Database.SqlQuery<int>(@"
                        SELECT CAST(VaiTro AS int)
                        FROM dbo.TaiKhoan
                        WHERE TenDangNhap = @Ten
                          AND TrangThai = 1;",
                        new SqlParameter("@Ten", User.Identity.Name)
                    ).SingleOrDefault();
                }
            }

            return PartialView("_Menu", vaiTro);
        }
    }
}