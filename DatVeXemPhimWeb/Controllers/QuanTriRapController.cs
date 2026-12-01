using System.Collections.Generic;
using System.Data.SqlClient;
using System.Linq;
using System.Text.RegularExpressions;
using System.Web.Mvc;
using DatVeXemPhimWeb.Models;

namespace DatVeXemPhimWeb.Controllers
{
    [Authorize]
    public class QuanTriRapController : Controller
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

                var model = new TrangQuanTriRap
                {
                    DanhSachRap = db.Database.SqlQuery<RapQuanTri>(@"
                        SELECT MaRap, TenRap, DiaChi
                        FROM dbo.Rap
                        ORDER BY TenRap, MaRap;").ToList(),

                    DanhSachPhong = db.Database.SqlQuery<PhongQuanTri>(@"
                        SELECT pc.MaPhong, pc.TenPhong, r.TenRap,
                               COUNT(g.MaGhe) AS TongGhe,
                               SUM(CASE WHEN g.LoaiGhe = 1 THEN 1 ELSE 0 END)
                                   AS SoGheThuong,
                               SUM(CASE WHEN g.LoaiGhe = 2 THEN 1 ELSE 0 END)
                                   AS SoGheVIP
                        FROM dbo.PhongChieu AS pc
                        JOIN dbo.Rap AS r ON r.MaRap = pc.MaRap
                        LEFT JOIN dbo.Ghe AS g ON g.MaPhong = pc.MaPhong
                        GROUP BY pc.MaPhong, pc.TenPhong, r.TenRap
                        ORDER BY r.TenRap, pc.TenPhong, pc.MaPhong;").ToList()
                };

                return View(model);
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public ActionResult ThemRap(string tenRap, string diaChi)
        {
            using (var db = new DatVeXemPhimEntities())
            {
                if (!LaQuanTriVien(db))
                    return HttpNotFound();

                tenRap = (tenRap ?? "").Trim();
                diaChi = (diaChi ?? "").Trim();

                if (tenRap.Length == 0 || tenRap.Length > 150 ||
                    diaChi.Length == 0 || diaChi.Length > 250)
                {
                    return QuayLai("Nhập tên rạp và địa chỉ hợp lệ.");
                }

                db.Database.ExecuteSqlCommand(@"
                    INSERT dbo.Rap (TenRap, DiaChi)
                    VALUES (@TenRap, @DiaChi);",
                    new SqlParameter("@TenRap", tenRap),
                    new SqlParameter("@DiaChi", diaChi));

                return QuayLai("Đã thêm rạp " + tenRap + ".");
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public ActionResult ThemPhong(int? maRap, string tenPhong)
        {
            using (var db = new DatVeXemPhimEntities())
            {
                if (!LaQuanTriVien(db))
                    return HttpNotFound();

                tenPhong = (tenPhong ?? "").Trim();

                if (!maRap.HasValue || maRap.Value <= 0 ||
                    tenPhong.Length == 0 || tenPhong.Length > 80)
                {
                    return QuayLai("Chọn rạp và nhập tên phòng hợp lệ.");
                }

                using (var giaoDich = db.Database.BeginTransaction())
                {
                    var ketQua = db.Database.SqlQuery<int>(@"
                        DECLARE @RapHopLe int;

                        SELECT @RapHopLe = MaRap
                        FROM dbo.Rap WITH (UPDLOCK, HOLDLOCK)
                        WHERE MaRap = @Rap;

                        IF @RapHopLe IS NULL
                        BEGIN
                            SELECT -1;
                            RETURN;
                        END;

                        IF EXISTS (
                            SELECT 1
                            FROM dbo.PhongChieu
                            WHERE MaRap = @Rap AND TenPhong = @TenPhong
                        )
                        BEGIN
                            SELECT -2;
                            RETURN;
                        END;

                        INSERT dbo.PhongChieu (MaRap, TenPhong)
                        VALUES (@Rap, @TenPhong);

                        SELECT 1;",
                        new SqlParameter("@Rap", maRap.Value),
                        new SqlParameter("@TenPhong", tenPhong)
                    ).Single();

                    if (ketQua != 1)
                    {
                        giaoDich.Rollback();

                        return QuayLai(ketQua == -1
                            ? "Rạp đã chọn không tồn tại."
                            : "Rạp này đã có phòng cùng tên.");
                    }

                    giaoDich.Commit();
                    return QuayLai("Đã thêm phòng " + tenPhong + ".");
                }
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public ActionResult ThemDayGhe(int? maPhong, string hangGhe,
            int? tuSo, int? denSo, int? loaiGhe)
        {
            using (var db = new DatVeXemPhimEntities())
            {
                if (!LaQuanTriVien(db))
                    return HttpNotFound();

                hangGhe = (hangGhe ?? "").Trim().ToUpperInvariant();

                if (!maPhong.HasValue || maPhong.Value <= 0 ||
                    !Regex.IsMatch(hangGhe, @"\A[A-Z]{1,3}\z") ||
                    !tuSo.HasValue || !denSo.HasValue ||
                    tuSo.Value < 1 || denSo.Value > 99 ||
                    tuSo.Value > denSo.Value ||
                    (loaiGhe != 1 && loaiGhe != 2))
                {
                    return QuayLai(
                        "Chọn phòng, nhập hàng ghế từ 1 đến 3 chữ cái và số ghế từ 1 đến 99.");
                }

                using (var giaoDich = db.Database.BeginTransaction())
                {
                    var ketQua = db.Database.SqlQuery<int>(@"
                        DECLARE @PhongHopLe int, @SoGhe int = @TuSo;

                        SELECT @PhongHopLe = MaPhong
                        FROM dbo.PhongChieu WITH (UPDLOCK, HOLDLOCK)
                        WHERE MaPhong = @Phong;

                        IF @PhongHopLe IS NULL
                        BEGIN
                            SELECT -1;
                            RETURN;
                        END;

                        IF EXISTS (
                            SELECT 1
                            FROM dbo.Ghe
                            WHERE MaPhong = @Phong
                              AND HangGhe = @Hang
                              AND SoGhe BETWEEN @TuSo AND @DenSo
                        )
                        BEGIN
                            SELECT -2;
                            RETURN;
                        END;

                        WHILE @SoGhe <= @DenSo
                        BEGIN
                            INSERT dbo.Ghe (MaPhong, HangGhe, SoGhe, LoaiGhe)
                            VALUES (@Phong, @Hang, @SoGhe, @LoaiGhe);

                            SET @SoGhe = @SoGhe + 1;
                        END;

                        SELECT @DenSo - @TuSo + 1;",
                        new SqlParameter("@Phong", maPhong.Value),
                        new SqlParameter("@Hang", hangGhe),
                        new SqlParameter("@TuSo", tuSo.Value),
                        new SqlParameter("@DenSo", denSo.Value),
                        new SqlParameter("@LoaiGhe", loaiGhe.Value)
                    ).Single();

                    if (ketQua <= 0)
                    {
                        giaoDich.Rollback();

                        return QuayLai(ketQua == -1
                            ? "Phòng đã chọn không tồn tại."
                            : "Dãy này có ghế trùng với ghế trong phòng. Hãy chọn khoảng số khác.");
                    }

                    giaoDich.Commit();

                    return QuayLai("Đã thêm " + ketQua + " ghế, từ "
                        + hangGhe + tuSo.Value + " đến " + hangGhe + denSo.Value + ".");
                }
            }
        }

        private ActionResult QuayLai(string thongBao)
        {
            TempData["ThongBaoQuanTriRap"] = thongBao;
            return RedirectToAction("Index");
        }
    }

    public class TrangQuanTriRap
    {
        public List<RapQuanTri> DanhSachRap { get; set; }
        public List<PhongQuanTri> DanhSachPhong { get; set; }
    }

    public class RapQuanTri
    {
        public int MaRap { get; set; }
        public string TenRap { get; set; }
        public string DiaChi { get; set; }
    }

    public class PhongQuanTri
    {
        public int MaPhong { get; set; }
        public string TenRap { get; set; }
        public string TenPhong { get; set; }
        public int TongGhe { get; set; }
        public int SoGheThuong { get; set; }
        public int SoGheVIP { get; set; }
    }
}