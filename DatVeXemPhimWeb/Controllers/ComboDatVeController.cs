using System.Collections.Generic;
using System.Data.SqlClient;
using System.Linq;
using System.Web.Mvc;
using DatVeXemPhimWeb.Models;

namespace DatVeXemPhimWeb.Controllers
{
    public class ComboDatVeController : KhachHangController
    {
        private const string SqlKiemTraGiuGhe = @"
            SELECT MIN(
                CASE
                    WHEN sg.MaDonDatVe = d.MaDonDatVe
                     AND sg.TrangThai = 1
                     AND sg.HetHanGiuLuc > SYSDATETIME()
                    THEN DATEDIFF(second, SYSDATETIME(), sg.HetHanGiuLuc)
                    ELSE 0
                END
            )
            FROM dbo.DonDatVe AS d
            JOIN dbo.ChiTietDatGhe AS ct ON ct.MaDonDatVe = d.MaDonDatVe
            LEFT JOIN dbo.SuatChieuGhe AS sg
                ON sg.MaSuatChieu = d.MaSuatChieu AND sg.MaGhe = ct.MaGhe
            WHERE d.MaDonDatVe = @Don AND d.TrangThaiDon = 0;";

        [HttpGet]
        public ActionResult Index(int id)
        {
            if (!DuocMoDon(id))
                return HttpNotFound();

            Response.Cache.SetNoStore();

            using (var db = new DatVeXemPhimEntities())
            {
                var don = db.Database.SqlQuery<DonChonCombo>(@"
                    SELECT d.MaDonDatVe, d.MaSuatChieu, d.TongTien,
                           (SELECT SUM(g.DonGiaLucDat)
                            FROM dbo.ChiTietDatGhe AS g
                            WHERE g.MaDonDatVe = d.MaDonDatVe) AS TienVe
                    FROM dbo.DonDatVe AS d
                    WHERE d.MaDonDatVe = @Don;",
                    new SqlParameter("@Don", id)
                ).SingleOrDefault();

                if (don == null)
                    return HttpNotFound();

                don.GiayConLai = db.Database.SqlQuery<int?>(
                    SqlKiemTraGiuGhe, new SqlParameter("@Don", id)
                ).Single() ?? 0;

                don.DanhSachCombo = db.Database.SqlQuery<DongComboDatVe>(@"
                    SELECT c.MaCombo, c.TenCombo, c.MoTa, c.GiaHienHanh,
                           COALESCE(ct.SoLuong, 0) AS SoLuong
                    FROM dbo.Combo AS c
                    LEFT JOIN dbo.ChiTietCombo AS ct
                        ON ct.MaCombo = c.MaCombo AND ct.MaDonDatVe = @Don
                    WHERE c.TrangThai = 1
                    ORDER BY c.MaCombo;",
                    new SqlParameter("@Don", id)
                ).ToList();

                return View(don);
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public ActionResult Luu(int id, int[] maCombo, int[] soLuong)
        {
            if (!DuocMoDon(id))
                return HttpNotFound();

            var cacMa = maCombo ?? new int[0];
            var cacSoLuong = soLuong ?? new int[0];

            if (!ModelState.IsValid ||
                cacMa.Length != cacSoLuong.Length ||
                cacMa.Any(x => x <= 0) ||
                cacMa.Distinct().Count() != cacMa.Length ||
                cacSoLuong.Any(x => x < 0 || x > 10))
            {
                TempData["ThongBaoCombo"] = "Mỗi combo phải có số lượng từ 0 đến 10.";
                return RedirectToAction("Index", new { id = id });
            }

            using (var db = new DatVeXemPhimEntities())
            using (var giaoDich = db.Database.BeginTransaction())
            {
                var maDon = db.Database.SqlQuery<int>(@"
                    SELECT MaDonDatVe
                    FROM dbo.DonDatVe WITH (UPDLOCK, HOLDLOCK)
                    WHERE MaDonDatVe = @Don AND TrangThaiDon = 0;",
                    new SqlParameter("@Don", id)
                ).SingleOrDefault();

                var giayConLai = db.Database.SqlQuery<int?>(
                    SqlKiemTraGiuGhe, new SqlParameter("@Don", id)
                ).Single() ?? 0;

                if (maDon == 0 || giayConLai <= 0)
                {
                    giaoDich.Rollback();
                    TempData["ThongBaoCombo"] =
                        "Đơn không còn đủ điều kiện để cập nhật combo.";
                    return RedirectToAction("Index", new { id = id });
                }

                var dangChoThanhToan = db.Database.SqlQuery<int>(@"
    SELECT COUNT(*)
    FROM dbo.ThanhToan
    WHERE MaDonDatVe = @Don AND TrangThaiThanhToan = 0;",
                    new SqlParameter("@Don", id)
                ).Single();

                if (dangChoThanhToan > 0)
                {
                    giaoDich.Rollback();

                    TempData["ThongBaoCombo"] =
                        "Đơn đang chờ kết quả thanh toán. Bạn chưa thể thay đổi combo.";

                    return RedirectToAction("Index", new { id = id });
                }

                db.Database.ExecuteSqlCommand(
                    "DELETE FROM dbo.ChiTietCombo WHERE MaDonDatVe = @Don;",
                    new SqlParameter("@Don", id)
                );

                for (var i = 0; i < cacMa.Length; i++)
                {
                    if (cacSoLuong[i] == 0)
                        continue;

                    var soDong = db.Database.SqlQuery<int>(@"
                        INSERT dbo.ChiTietCombo
                            (MaDonDatVe, MaCombo, SoLuong, DonGiaLucDat)
                        SELECT @Don, MaCombo, @SoLuong, GiaHienHanh
                        FROM dbo.Combo
                        WHERE MaCombo = @Combo AND TrangThai = 1;

                        SELECT @@ROWCOUNT;",
                        new SqlParameter("@Don", id),
                        new SqlParameter("@Combo", cacMa[i]),
                        new SqlParameter("@SoLuong", cacSoLuong[i])
                    ).Single();

                    if (soDong != 1)
                    {
                        giaoDich.Rollback();
                        TempData["ThongBaoCombo"] =
                            "Có combo vừa ngừng bán. Bạn hãy chọn lại.";
                        return RedirectToAction("Index", new { id = id });
                    }
                }

                db.Database.ExecuteSqlCommand(@"
                    UPDATE dbo.DonDatVe
                    SET TongTien =
                        COALESCE((SELECT SUM(DonGiaLucDat)
                                  FROM dbo.ChiTietDatGhe
                                  WHERE MaDonDatVe = @Don), 0)
                        + COALESCE((SELECT SUM(SoLuong * DonGiaLucDat)
                                    FROM dbo.ChiTietCombo
                                    WHERE MaDonDatVe = @Don), 0)
                    WHERE MaDonDatVe = @Don;",
                    new SqlParameter("@Don", id)
                );

                giayConLai = db.Database.SqlQuery<int?>(
                    SqlKiemTraGiuGhe, new SqlParameter("@Don", id)
                ).Single() ?? 0;

                if (giayConLai <= 0)
                {
                    giaoDich.Rollback();
                    TempData["ThongBaoCombo"] = "Ghế đã hết hạn giữ trong lúc lưu.";
                    return RedirectToAction("Index", new { id = id });
                }

                giaoDich.Commit();
            }

            return RedirectToAction("Index", "ThanhToan", new { id = id });
        }
    }

    public class DonChonCombo
    {
        public int MaDonDatVe { get; set; }
        public int MaSuatChieu { get; set; }
        public decimal TongTien { get; set; }
        public decimal TienVe { get; set; }
        public int GiayConLai { get; set; }
        public List<DongComboDatVe> DanhSachCombo { get; set; }
    }

    public class DongComboDatVe
    {
        public int MaCombo { get; set; }
        public string TenCombo { get; set; }
        public string MoTa { get; set; }
        public decimal GiaHienHanh { get; set; }
        public int SoLuong { get; set; }
    }
}