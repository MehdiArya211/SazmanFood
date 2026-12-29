using BLL.Interface;
using Domain.Entities.FoodReservation;
using DTO.Base;
using DTO.Entities.FoodReservation;
using Infrastructure.Data;
using Microsoft.AspNetCore.Mvc;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace BLL.ReserveManagment
{
    public interface IFoodReserveManager : IManager<FoodReserve, ApplicationContext>
    {
        public BaseResult AddToReserveAndReserveDetail(FoodReserveDTO model);

        Task<List<WeeklyFoodReserveDTO>> GetWeeklyFoodReserve(long userId);
        Task<List<WeeklyFoodReserveDTO>> GetFoodReservesForPrint(long userId, IReadOnlyCollection<long> detailIds);
        BaseResult RecordPrintAttempt(IReadOnlyCollection<long> detailIds, long userId, int maxPrintCount);
        IReadOnlyDictionary<long, string> GetLegacyDeliveryQrImages(
            IReadOnlyCollection<long> detailIds, long userId, string siteBaseUrl);
        string GetPersonalTicketQrImage(long detailId, long userId, string siteBaseUrl);
        BaseResult ConfirmPrintedTicket(long detailId, long ticketNumber);
        //Task PrintFoodReserveAsync(long userId);
        Task<BaseResult> PrintFoodReserveAsync(List<long> foodReserveDetaileIds, long UserId, string FullName, bool useMachineDefaultPrinter = false);

        List<FoodReserveDetail> GetFoodReserveDetail(long userId, DateTime? serviceDate = null);

        /// <summary>
        /// ثبت/ویرایش یک‌مرحله‌ای رزرو هفتگی بدون حذف رکوردهای قفل‌شده.
        /// editableDayIds روزهایی هستند که مهلت رزروشان هنوز نگذشته است.
        /// </summary>
        BaseResult SaveWeeklyReservation(
            FoodReserveDTO model,
            IReadOnlyCollection<(long DayId, long MealId)> editableSlots);

        BaseResult CancelReservation(long userId, DateTime weekStartDate, long dayId, long? mealId = null);

    }
}
