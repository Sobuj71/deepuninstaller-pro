namespace DeepUninstaller.Services;

/// <summary>A fix the user may run. Command runs in a visible window; Uri opens a Windows screen.</summary>
public sealed record TroubleFix(string LabelEn, string LabelBn, string? Command = null, string? Uri = null,
    string WarnEn = "", string WarnBn = "");

public sealed record TroubleTopic(string TitleEn, string TitleBn, string[] StepsEn, string[] StepsBn, TroubleFix[] Fixes);

/// <summary>Common Windows problems. Nothing here touches drivers, service settings or the registry.</summary>
public static class TroubleshootGuide
{
    public static readonly TroubleTopic[] Topics =
    [
        new("The PC is slow", "পিসি ধীর হয়ে গেছে",
            ["Restart the PC. Shut down alone does not fully restart Windows.",
             "Turn off startup programs you do not need.",
             "Keep at least 15% of drive C: free.",
             "If an old hard disk (HDD) is the Windows drive, an SSD makes the biggest difference."],
            ["পিসি একবার Restart দিন। শুধু Shut down করলে উইন্ডোজ পুরোপুরি নতুন করে চালু হয় না।",
             "যেসব প্রোগ্রাম চালু হওয়ার সময় দরকার নেই, সেগুলো স্টার্টআপ থেকে বন্ধ করুন।",
             "C: ড্রাইভে অন্তত ১৫% জায়গা খালি রাখুন।",
             "উইন্ডোজ পুরোনো হার্ডডিস্কে (HDD) থাকলে SSD লাগালে সবচেয়ে বেশি গতি বাড়ে।"],
            [new("Open startup settings", "স্টার্টআপ সেটিংস খুলুন", Uri: "ms-settings:startupapps")]),

        new("Internet or websites do not open", "ইন্টারনেট বা ওয়েবসাইট খুলছে না",
            ["Check whether your phone works on the same Wi-Fi. If not, restart the router.",
             "Turn Aeroplane mode on and off.",
             "If only some sites fail, clear the DNS cache below. Windows builds it again by itself."],
            ["একই Wi-Fi-তে ফোনে নেট চলছে কি না দেখুন। না চললে রাউটার বন্ধ করে আবার চালু করুন।",
             "Aeroplane mode একবার চালু করে আবার বন্ধ করুন।",
             "শুধু কিছু সাইট না খুললে নিচ থেকে DNS ক্যাশ মুছুন। উইন্ডোজ নিজে থেকেই আবার তৈরি করে নেয়।"],
            [new("Clear DNS cache", "DNS ক্যাশ মুছুন", "ipconfig /flushdns"),
             new("Open network settings", "নেটওয়ার্ক সেটিংস খুলুন", Uri: "ms-settings:network-status")]),

        new("No sound", "শব্দ আসছে না",
            ["Check the volume and that the right speaker or headphone is chosen.",
             "Unplug the headphone or speaker and plug it in again.",
             "Restart the Windows audio service below. Sound stops for a few seconds."],
            ["ভলিউম ঠিক আছে কি না আর সঠিক স্পিকার বা হেডফোন বাছা আছে কি না দেখুন।",
             "হেডফোন বা স্পিকার খুলে আবার লাগান।",
             "নিচ থেকে উইন্ডোজের অডিও সার্ভিস আবার চালু করুন। কয়েক সেকেন্ড শব্দ বন্ধ থাকবে।"],
            [new("Restart audio service", "অডিও সার্ভিস আবার চালু করুন", "net stop audiosrv /y & net start audiosrv"),
             new("Open sound settings", "সাউন্ড সেটিংস খুলুন", Uri: "ms-settings:sound")]),

        new("Printer does not print", "প্রিন্টার প্রিন্ট করছে না",
            ["Check power, cable, paper and ink.",
             "Make the right printer the default one.",
             "If jobs are stuck in the queue, clear it below and print again."],
            ["প্রিন্টারের পাওয়ার, তার, কাগজ আর কালি দেখুন।",
             "সঠিক প্রিন্টারটি Default হিসেবে বাছুন।",
             "প্রিন্ট আটকে থাকলে নিচ থেকে লাইন খালি করে আবার প্রিন্ট দিন।"],
            [new("Clear stuck print jobs", "আটকে থাকা প্রিন্ট মুছুন",
                 "net stop spooler /y & del /q /f \"%SystemRoot%\\System32\\spool\\PRINTERS\\*\" & net start spooler",
                 WarnEn: "Every document waiting to print will be removed. You will have to print them again.",
                 WarnBn: "প্রিন্টের অপেক্ষায় থাকা সব ডকুমেন্ট মুছে যাবে। আবার প্রিন্ট দিতে হবে।"),
             new("Open printer settings", "প্রিন্টার সেটিংস খুলুন", Uri: "ms-settings:printers")]),

        new("Drive C: is full", "C: ড্রাইভ ভরে গেছে",
            ["Empty the Recycle Bin and clear the Downloads folder of files you do not need.",
             "Run the Junk Files Cleaner and the Large File Finder in this app.",
             "Uninstall programs you no longer use."],
            ["Recycle Bin খালি করুন, আর Downloads ফোল্ডার থেকে অদরকারি ফাইল সরান।",
             "এই অ্যাপের জাঙ্ক ফাইল ক্লিনার আর বড় ফাইল ফাইন্ডার চালান।",
             "যে প্রোগ্রাম আর ব্যবহার করেন না সেগুলো আনইনস্টল করুন।"],
            [new("Open storage settings", "স্টোরেজ সেটিংস খুলুন", Uri: "ms-settings:storagesense")]),

        new("Windows shows errors or programs crash", "উইন্ডোজে এরর আসছে বা প্রোগ্রাম বন্ধ হয়ে যাচ্ছে",
            ["First run the system file check. It takes 10 to 30 minutes. Do not turn the PC off.",
             "If it says it could not repair some files, run the Windows image repair. It needs internet."],
            ["আগে সিস্টেম ফাইল পরীক্ষা চালান। ১০ থেকে ৩০ মিনিট লাগে। এই সময় পিসি বন্ধ করবেন না।",
             "কিছু ফাইল ঠিক করতে পারেনি বললে উইন্ডোজ ইমেজ মেরামত চালান। এতে ইন্টারনেট লাগে।"],
            [new("Check system files (SFC)", "সিস্টেম ফাইল পরীক্ষা (SFC)", "sfc /scannow",
                 WarnEn: "Damaged Windows files will be replaced with good copies.",
                 WarnBn: "নষ্ট উইন্ডোজ ফাইল থাকলে ভালো কপি দিয়ে বদলে দেওয়া হবে।"),
             new("Repair Windows image (DISM)", "উইন্ডোজ ইমেজ মেরামত (DISM)", "DISM /Online /Cleanup-Image /RestoreHealth",
                 WarnEn: "Downloads repair files from Microsoft and replaces damaged Windows components.",
                 WarnBn: "Microsoft থেকে ফাইল নামিয়ে উইন্ডোজের নষ্ট অংশ বদলে দেবে।")]),

        new("Windows Update fails", "উইন্ডোজ আপডেট হচ্ছে না",
            ["Restart the PC and try again.",
             "Make sure drive C: has at least 10 GB free and the date and time are right.",
             "Run the Windows troubleshooter."],
            ["পিসি Restart দিয়ে আবার চেষ্টা করুন।",
             "C: ড্রাইভে অন্তত ১০ GB খালি আছে আর তারিখ-সময় ঠিক আছে কি না দেখুন।",
             "উইন্ডোজের নিজস্ব Troubleshooter চালান।"],
            [new("Open Windows troubleshooters", "উইন্ডোজ ট্রাবলশুটার খুলুন", Uri: "ms-settings:troubleshoot"),
             new("Open Windows Update", "উইন্ডোজ আপডেট খুলুন", Uri: "ms-settings:windowsupdate")]),

        new("Date or time is wrong", "তারিখ বা সময় ভুল দেখাচ্ছে",
            ["Check the time zone: Bangladesh is UTC+06:00.",
             "Sync the clock with the internet below.",
             "If the time resets every time the PC is off, the small motherboard battery is likely weak."],
            ["টাইম জোন দেখুন: বাংলাদেশ হলো UTC+06:00।",
             "নিচ থেকে ইন্টারনেটের সাথে ঘড়ি মিলিয়ে নিন।",
             "পিসি বন্ধ করলেই সময় নষ্ট হলে মাদারবোর্ডের ছোট ব্যাটারি সম্ভবত দুর্বল।"],
            [new("Sync the clock", "ঘড়ি মিলিয়ে নিন", "net start w32time & w32tm /resync"),
             new("Open date & time settings", "তারিখ-সময় সেটিংস খুলুন", Uri: "ms-settings:dateandtime")]),

        new("Blue screen or sudden restarts", "নীল পর্দা বা হঠাৎ রিস্টার্ট",
            ["Note the stop code written on the blue screen.",
             "Think what changed just before: a new program, driver or device. Remove it.",
             "Check that fans spin and air vents are not blocked.",
             "Check the drive below. This only reads and changes nothing."],
            ["নীল পর্দায় লেখা Stop code টুকে রাখুন।",
             "সমস্যা শুরুর আগে কী বদলেছিল ভাবুন: নতুন প্রোগ্রাম, ড্রাইভার বা ডিভাইস। সেটা সরান।",
             "ফ্যান ঘুরছে আর বাতাস বের হওয়ার পথ বন্ধ নেই কি না দেখুন।",
             "নিচ থেকে ড্রাইভ পরীক্ষা করুন। এটি শুধু পড়ে দেখে, কিছু বদলায় না।"],
            [new("Check drive C: (read only)", "C: ড্রাইভ পরীক্ষা (শুধু দেখা)", "chkdsk %SystemDrive%")])
    ];

    public static readonly (string En, string Bn)[] Tips =
    [
        ("Keep a copy of important files on a pen drive or online. A repair can never replace a lost file.",
         "দরকারি ফাইলের একটা কপি পেনড্রাইভে বা অনলাইনে রাখুন। মেরামত করে হারানো ফাইল ফেরত আনা যায় না।"),
        ("Turn System Restore on and make a restore point before big changes.",
         "System Restore চালু রাখুন আর বড় কোনো পরিবর্তনের আগে রিস্টোর পয়েন্ট বানান।"),
        ("Let Windows Update finish. Turning the PC off in the middle can break Windows.",
         "উইন্ডোজ আপডেট শেষ হতে দিন। মাঝপথে পিসি বন্ধ করলে উইন্ডোজ নষ্ট হতে পারে।"),
        ("Keep Windows Security (antivirus) on, and do not install cracked software.",
         "Windows Security (অ্যান্টিভাইরাস) চালু রাখুন, আর ক্র্যাক সফটওয়্যার ইনস্টল করবেন না।"),
        ("Clean dust from fans every few months and do not block the air vents.",
         "কয়েক মাস পরপর ফ্যানের ধুলা পরিষ্কার করুন, বাতাস চলাচলের পথ খোলা রাখুন।"),
        ("A desktop with a UPS is much safer against sudden power cuts.",
         "ডেস্কটপে UPS থাকলে হঠাৎ কারেন্ট গেলেও পিসি অনেক নিরাপদ থাকে।")
    ];
}
