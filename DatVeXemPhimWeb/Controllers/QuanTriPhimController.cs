using System;
using System.Collections.Generic;
using System.Data.SqlClient;
using System.Linq;
using System.Text.RegularExpressions;
using System.Web.Mvc;
using DatVeXemPhimWeb.Models;

namespace DatVeXemPhimWeb.Controllers
{
    [Authorize]
    public class QuanTriPhimController : Controller
    {
        [HttpGet]
        public ActionResult Index(int id = 0)
        {
            using (var db = new DatVeXemPhimEntities())
            {
                if (!LaQuanTriVien(db))
                    return HttpNotFound();

                Response.Cache.SetNoStore();

                var model = new TrangQuanTriPhim
                {
                    DanhSachPhim = db.Database.SqlQuery<PhimSuaQuanTri>(@"
                        SELECT MaPhim, TenPhim, TheLoai, DaoDien,
                               DienVien, MoTa, LinkTrailer, AnhPoster
                        FROM dbo.Phim
                        ORDER BY TenPhim, MaPhim;").ToList()
                };

                if (id > 0)
                {
                    model.PhimDangSua = model.DanhSachPhim
                        .SingleOrDefault(p => p.MaPhim == id);

                    if (model.PhimDangSua == null)
                        return HttpNotFound();
                }

                return View(model);
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public ActionResult Luu(PhimSuaQuanTri phim)
        {
            using (var db = new DatVeXemPhimEntities())
            {
                if (!LaQuanTriVien(db))
                    return HttpNotFound();

                if (phim == null || phim.MaPhim <= 0)
                    return HttpNotFound();

                phim.TenPhim = LamSach(phim.TenPhim);
                phim.TheLoai = LamSach(phim.TheLoai);
                phim.DaoDien = LamSach(phim.DaoDien);
                phim.DienVien = LamSach(phim.DienVien);
                phim.MoTa = LamSach(phim.MoTa);
                phim.LinkTrailer = LamSach(phim.LinkTrailer);
                phim.AnhPoster = LamSach(phim.AnhPoster);

                if (phim.TenPhim.Length == 0 || phim.TenPhim.Length > 150
                    || phim.TheLoai.Length == 0 || phim.TheLoai.Length > 150
                    || phim.DaoDien.Length > 150 || phim.DienVien.Length > 500
                    || phim.MoTa.Length > 1000 || phim.LinkTrailer.Length > 500
                    || phim.AnhPoster.Length > 150)
                {
                    return HienLoi(db, phim,
                        "Kiểm tra tên phim, thể loại và độ dài các nội dung.");
                }

                Uri trailer;
                if (phim.LinkTrailer.Length > 0 &&
                    (!Uri.TryCreate(phim.LinkTrailer, UriKind.Absolute, out trailer)
                     || trailer.Scheme != Uri.UriSchemeHttps))
                {
                    return HienLoi(db, phim, "Link trailer phải là địa chỉ HTTPS.");
                }

                if (phim.AnhPoster.Length > 0 &&
                    (!Regex.IsMatch(phim.AnhPoster, @"\A[a-z0-9-]+\.jpg\z")
                     || !System.IO.File.Exists(
                         Server.MapPath("~/Content/Images/" + phim.AnhPoster))))
                {
                    return HienLoi(db, phim,
                        "Nhập tên file .jpg đã có trong Content/Images, ví dụ mai.jpg.");
                }

                var soDong = db.Database.SqlQuery<int>(@"
                    UPDATE dbo.Phim
                    SET TenPhim = @TenPhim, TheLoai = @TheLoai,
                        DaoDien = NULLIF(@DaoDien, N''),
                        DienVien = NULLIF(@DienVien, N''),
                        MoTa = NULLIF(@MoTa, N''),
                        LinkTrailer = NULLIF(@Trailer, N''),
                        AnhPoster = NULLIF(@Poster, N'')
                    WHERE MaPhim = @Phim;
                    SELECT @@ROWCOUNT;",
                    new SqlParameter("@Phim", phim.MaPhim),
                    new SqlParameter("@TenPhim", phim.TenPhim),
                    new SqlParameter("@TheLoai", phim.TheLoai),
                    new SqlParameter("@DaoDien", phim.DaoDien),
                    new SqlParameter("@DienVien", phim.DienVien),
                    new SqlParameter("@MoTa", phim.MoTa),
                    new SqlParameter("@Trailer", phim.LinkTrailer),
                    new SqlParameter("@Poster", phim.AnhPoster)
                ).Single();

                if (soDong != 1)
                    return HttpNotFound();

                TempData["ThongBaoQuanTriPhim"] = "Đã lưu thông tin phim.";
                return RedirectToAction("Index", new { id = phim.MaPhim });
            }
        }

        private ActionResult HienLoi(DatVeXemPhimEntities db,
            PhimSuaQuanTri phim, string loi)
        {
            Response.Cache.SetNoStore();
            ModelState.AddModelError("", loi);

            return View("Index", new TrangQuanTriPhim
            {
                PhimDangSua = phim,
                DanhSachPhim = db.Database.SqlQuery<PhimSuaQuanTri>(@"
                    SELECT MaPhim, TenPhim FROM dbo.Phim
                    ORDER BY TenPhim, MaPhim;").ToList()
            });
        }

        private bool LaQuanTriVien(DatVeXemPhimEntities db)
        {
            return db.Database.SqlQuery<int>(@"
                SELECT COUNT(*)
                FROM dbo.TaiKhoan
                WHERE TenDangNhap = @Ten
                  AND VaiTro = 3 AND TrangThai = 1;",
                new SqlParameter("@Ten", User.Identity.Name)
            ).Single() == 1;
        }

        private static string LamSach(string giaTri)
        {
            return (giaTri ?? "").Trim();
        }
    }

    public class TrangQuanTriPhim
    {
        public List<PhimSuaQuanTri> DanhSachPhim { get; set; }
        public PhimSuaQuanTri PhimDangSua { get; set; }
    }

    public class PhimSuaQuanTri
    {
        public int MaPhim { get; set; }
        public string TenPhim { get; set; }
        public string TheLoai { get; set; }
        public string DaoDien { get; set; }
        public string DienVien { get; set; }
        public string MoTa { get; set; }
        public string LinkTrailer { get; set; }
        public string AnhPoster { get; set; }
    }
}