using System.Collections.Generic;

namespace uYouWin.Services.Localization
{
    public sealed partial class LocalizationService
    {
        static partial void AddSettingsTranslations(Dictionary<string, string[]> entries)
        {
            entries["Settings saved."] = new[] { "设置已保存。", "設定已儲存。" };
            entries["Display language saved."] = new[] { "显示语言已保存。", "顯示語言已儲存。" };
            entries["Close"] = new[] { "关闭", "關閉" };
            entries["Failed to save display language: {0}"] = new[] { "保存显示语言失败：{0}", "儲存顯示語言失敗：{0}" };
            entries["Failed to save settings: {0}"] = new[] { "保存设置失败：{0}", "儲存設定失敗：{0}" };
            entries["Testing connection..."] = new[] { "正在测试连接…", "正在測試連線…" };
            entries["Connection succeeded. Received {0} result(s)."] = new[] { "连接成功。收到 {0} 项结果。", "連線成功。收到 {0} 項結果。" };
            entries["Successfully connected to \"{0}\".\n\nReceived {1} result(s) for a test search."] = new[] { "已成功连接到“{0}”。\n\n测试搜索收到 {1} 项结果。", "已成功連線至「{0}」。\n\n測試搜尋收到 {1} 項結果。" };
            entries["Test Connection"] = new[] { "测试连接", "測試連線" };
            entries["Please enter an API key before testing the connection."] = new[] { "请先输入 API 密钥，再测试连接。", "請先輸入 API 金鑰，再測試連線。" };
            entries["Connection failed: {0}"] = new[] { "连接失败：{0}", "連線失敗：{0}" };
            entries["Connection failed:\n\n{0}"] = new[] { "连接失败：\n\n{0}", "連線失敗：\n\n{0}" };
            entries["Unexpected error: {0}"] = new[] { "发生意外错误：{0}", "發生非預期錯誤：{0}" };
            entries["Unexpected error:\n\n{0}"] = new[] { "发生意外错误：\n\n{0}", "發生非預期錯誤：\n\n{0}" };
            entries["Maximum video height must be a positive number."] = new[] { "视频最大高度必须为正数。", "影片最大高度必須為正數。" };
            entries["Target audio bitrate must be a positive number."] = new[] { "目标音频比特率必须为正数。", "目標音訊位元率必須為正數。" };
            entries["Saved. Applies to the next video opened."] = new[] { "已保存。将应用于下一个打开的视频。", "已儲存。將套用於下一個開啟的影片。" };
            entries["Failed to save playback settings: {0}"] = new[] { "保存播放设置失败：{0}", "儲存播放設定失敗：{0}" };
            entries["Importing subscriptions..."] = new[] { "正在导入订阅…", "正在匯入訂閱…" };
            entries["No subscription records found. Select a subscriptions CSV."] = new[] { "未找到订阅记录。请选择订阅 CSV 文件。", "找不到訂閱記錄。請選擇訂閱 CSV 檔案。" };
            entries["No watch records found. Select a watch-history CSV."] = new[] { "未找到观看记录。请选择观看历史 CSV 文件。", "找不到觀看記錄。請選擇觀看紀錄 CSV 檔案。" };
            entries["No playlist videos found. Select a playlist videos CSV."] = new[] { "未找到播放列表视频。请选择播放列表视频 CSV 文件。", "找不到播放清單影片。請選擇播放清單影片 CSV 檔案。" };
            entries["No search records found. Select a search-history CSV."] = new[] { "未找到搜索记录。请选择搜索历史 CSV 文件。", "找不到搜尋記錄。請選擇搜尋紀錄 CSV 檔案。" };
            entries["Processed {0} subscriptions."] = new[] { "已处理 {0} 项订阅。", "已處理 {0} 項訂閱。" };
            entries["Processed {0} watch-history entries."] = new[] { "已处理 {0} 条观看记录。", "已處理 {0} 筆觀看紀錄。" };
            entries["Processed {0} playlists."] = new[] { "已处理 {0} 个播放列表。", "已處理 {0} 個播放清單。" };
            entries["Processed {0} search-history entries."] = new[] { "已处理 {0} 条搜索记录。", "已處理 {0} 筆搜尋紀錄。" };
            entries["Failed to import subscriptions: {0}"] = new[] { "导入订阅失败：{0}", "匯入訂閱失敗：{0}" };
            entries["Import failed: {0}"] = new[] { "导入失败：{0}", "匯入失敗：{0}" };
            entries["Takeout CSV files (*.csv)"] = new[] { "Takeout CSV 文件 (*.csv)", "Takeout CSV 檔案 (*.csv)" };
            entries["Select an archive export file"] = new[] { "选择存档导出文件", "選擇封存匯出檔案" };
        }
    }
}
