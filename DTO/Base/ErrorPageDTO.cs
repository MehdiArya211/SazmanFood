using System;
using System.Collections.Generic;
using System.Text;

namespace DTO.Base
{
    /// <summary>
    /// مدل لازم برای نمایش خطا
    /// </summary>
    public class ErrorPageDTO
    {
        /// <summary>
        /// کد خطا مثل 404، 500 و ...
        /// </summary>
        public string ErrorCode { get; set; }

        /// <summary>
        /// عنوان خطا
        /// </summary>
        public string Title { get; set; }

        /// <summary>
        /// توضیحات خطا
        /// </summary>
        public string Description { get; set; }

        /// <summary>شناسه‌ای که خطای ثبت‌شده را در گزارش‌ها پیدا می‌کند.</summary>
        public string DiagnosticId { get; set; }

        /// <summary>توضیح قابل‌فهم فارسی دربارهٔ نوع خطا.</summary>
        public string PersianExplanation { get; set; }

        /// <summary>پیام خام خطای برنامه.</summary>
        public string SystemMessage { get; set; }

        /// <summary>جزئیات کامل فنی خطا.</summary>
        public string TechnicalDetails { get; set; }

        public string RequestPath { get; set; }
        public bool ShowTechnicalDetails { get; set; }


        #region سازنده
        public ErrorPageDTO(string errorCode, string title, string description)
        {
            ErrorCode = errorCode;
            Title = title;
            Description = description;
        }

        public ErrorPageDTO()
        {

        } 
        #endregion
    }
}
