using System.Collections.Generic;
using System.Data.SqlClient;
using System.Linq;
using System.Web.Mvc;
using DatVeXemPhimWeb.Models;

namespace DatVeXemPhimWeb.Controllers
{
    [Authorize]
    public class QuanTriKinhDoanhController : Controller
    {
        private bool LaQuanTriVien(DatVeXemPhimEntities db)
        {
            return db.Database.SqlQuery<int>(@"
                SELECT COUNT(*)
                FROM dbo.TaiKhoan
                WHERE TenDangNhap = @Ten
                  AND VaiTro = 3
                  AND TrangThai = 1;",
                new SqlParameter("@Ten", User.Identity.Name)
            ).Single() == 1;
        }

        [HttpGet]
        public ActionResult Index()
        {
            using (var db = new DatVeXemPhimEntities())
            {
                if (!LaQuanTriVien(db))
                    return HttpNotFound();

                Response.Cache.SetNoStore();

                return View(new TrangQuanTriKinhDoanh
                {
                    DanhSachCombo = db.Database.SqlQuery<ComboQuanTri>(@"
                        SELECT MaCombo, TenCombo, MoTa, GiaHienHanh, TrangThai
                        FROM dbo.Combo
                        ORDER BY TrangThai DESC, TenCombo, MaCombo;").ToList()
                });
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public ActionResult LuuCombo(int? maCombo, string tenCombo,
            string moTa, int? giaHienHanh, int? trangThai)
        {
            using (var db = new DatVeXemPhimEntities())
            {
                if (!LaQuanTriVien(db))
                    return HttpNotFound();

                tenCombo = (tenCombo ?? "").Trim();
                moTa = (moTa ?? "").Trim();

                if (!ModelState.IsValid ||
                    tenCombo.Length == 0 || tenCombo.Length > 120 ||
                    moTa.Length > 500 ||
                    !giaHienHanh.HasValue || giaHienHanh.Value <= 0 ||
                    (trangThai != 0 && trangThai != 1) ||
                    (maCombo.HasValue && maCombo.Value <= 0))
                {
                    return QuayLai(
                        "Kiểm tra tên, mô tả, giá và trạng thái của combo.");
                }

                if (!maCombo.HasValue)
                {
                    db.Database.ExecuteSqlCommand(@"
                        INSERT dbo.Combo (TenCombo, MoTa, GiaHienHanh, TrangThai)
                        VALUES (@Ten, NULLIF(@MoTa, N''), @Gia, @TrangThai);",
                        new SqlParameter("@Ten", tenCombo),
                        new SqlParameter("@MoTa", moTa),
                        new SqlParameter("@Gia", giaHienHanh.Value),
                        new SqlParameter("@TrangThai", trangThai.Value));

                    return QuayLai("Đã thêm combo " + tenCombo + ".");
                }

                var soDong = db.Database.SqlQuery<int>(@"
                    UPDATE dbo.Combo
                    SET TenCombo = @Ten,
                        MoTa = NULLIF(@MoTa, N''),
                        GiaHienHanh = @Gia,
                        TrangThai = @TrangThai
                    WHERE MaCombo = @Combo;
                    SELECT @@ROWCOUNT;",
                    new SqlParameter("@Ten", tenCombo),
                    new SqlParameter("@MoTa", moTa),
                    new SqlParameter("@Gia", giaHienHanh.Value),
                    new SqlParameter("@TrangThai", trangThai.Value),
                    new SqlParameter("@Combo", maCombo.Value)
                ).Single();

                return QuayLai(soDong == 1
                    ? "Đã cập nhật combo " + tenCombo + "."
                    : "Không tìm thấy combo cần cập nhật.");
            }
        }

        private ActionResult QuayLai(string thongBao)
        {
            TempData["ThongBaoQuanTriKinhDoanh"] = thongBao;
            return RedirectToAction("Index");
        }
    }

    public class TrangQuanTriKinhDoanh
    {
        public List<ComboQuanTri> DanhSachCombo { get; set; }
    }

    public class ComboQuanTri
    {
        public int MaCombo { get; set; }
        public string TenCombo { get; set; }
        public string MoTa { get; set; }
        public decimal GiaHienHanh { get; set; }
        public byte TrangThai { get; set; }
    }
}
