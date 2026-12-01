using System.Data.SqlClient;
using System.Linq;
using System.Web.Mvc;
using DatVeXemPhimWeb.Models;

namespace DatVeXemPhimWeb.Controllers
{
    public abstract class KhachHangController : Controller
    {
        protected int LayMaKhachHang()
        {
            if (!User.Identity.IsAuthenticated)
                return 0;

            using (var db = new DatVeXemPhimEntities())
            {
                return db.Database.SqlQuery<int>(@"
                    SELECT MaTaiKhoan
                    FROM dbo.TaiKhoan
                    WHERE TenDangNhap = @TenDangNhap
                      AND VaiTro = 1
                      AND TrangThai = 1;",
                    new SqlParameter("@TenDangNhap", User.Identity.Name)
                ).SingleOrDefault();
            }
        }

        protected bool DuocMoDon(int id)
        {
            var maKhachHang = LayMaKhachHang();

            if (id <= 0 || maKhachHang == 0)
                return false;

            using (var db = new DatVeXemPhimEntities())
            {
                return db.Database.SqlQuery<int>(@"
                    SELECT COUNT(*)
                    FROM dbo.DonDatVe
                    WHERE MaDonDatVe = @Don AND MaTaiKhoan = @Khach;",
                    new SqlParameter("@Don", id),
                    new SqlParameter("@Khach", maKhachHang)
                ).Single() == 1;
            }
        }
    }
}