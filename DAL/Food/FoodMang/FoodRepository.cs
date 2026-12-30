using DAL.Interface;
using Domain.Entities.FoodManage;
using DTO.DataTable;
using DTO.Entities.FoodMang;
using Microsoft.EntityFrameworkCore;
using System.Linq;
using Z.EntityFramework.Plus;
using System.Linq.Dynamic.Core;

namespace DAL
{
    public class FoodRepository : Repository<Foods>, IFoodRepository
    {
        public FoodRepository(DbContext _Context) : base(_Context)
        {

        }

        public DataTableResponseDTO<FoodDTO> GetDataTableDTO(DataTableSearchDTO searchData, FoodFilterDTO filters)
        {
            var model = new DataTableResponseDTO<FoodDTO>();

            // تعداد کل باید فقط شامل غذاهای حذف‌نشده باشد.
            var activeFoods = Entities.Where(d => d.IsDeleted == false);
            var recordTotal = activeFoods.DeferredCount().FutureValue();

            // جستجوی سراسری DataTables بر اساس بخشی از نام غذا.
            // یکسان‌سازی ی و ک فارسی/عربی مانع از جا افتادن نام‌های قدیمی می‌شود.
            var matchingFoods = activeFoods;
            var searchValue = searchData.searchValue?.Trim();
            if (!string.IsNullOrEmpty(searchValue))
            {
                var srch = searchValue.Replace("ي", "ی").Replace("ك", "ک");
                matchingFoods = matchingFoods.Where(s => s.Title != null &&
                    s.Title.Replace("ي", "ی").Replace("ك", "ک").Contains(srch));
            }

            var recordsFiltered = matchingFoods.DeferredCount().FutureValue();

            // مرتب‌سازی و صفحه‌بندی پس از اعمال فیلتر نام غذا.
            var sortCol = searchData.sortColumnName;
            var selectedQuery = matchingFoods.OrderBy(sortCol + " " + searchData.sortDirection)
                                             .Skip(searchData.start);
            // DataTables برای گزینه «همه» مقدار -1 ارسال می‌کند.
            if (searchData.length != -1)
                selectedQuery = selectedQuery.Take(searchData.length);

            var selectedModel = selectedQuery.Select(FoodDTO.Selector).Future();

            model.data = selectedModel.ToList();
            model.recordsTotal = recordTotal.Value;
            model.recordsFiltered = recordsFiltered.Value;
            model.draw = searchData.draw;
            return model;
        }
    }
}
