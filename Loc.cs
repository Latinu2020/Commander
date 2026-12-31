using System.Globalization;

namespace Commander;

/// <summary>Texte în engleză și română. Loc.T("cheie") sau Loc.F("cheie", args).</summary>
public static class Loc
{
    public static string Lang { get; private set; } =
        CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "ro" ? "ro" : "en";

    public static event Action? Changed;

    public static void SetLanguage(string lang)
    {
        if (lang != "en" && lang != "ro") lang = "en";
        if (lang == Lang) return;
        Lang = lang;
        Changed?.Invoke();
    }

    public static string T(string key) =>
        Strings.TryGetValue(key, out var v) ? (Lang == "ro" ? v.ro : v.en) : key;

    public static string F(string key, params object[] args) => string.Format(T(key), args);

    private static readonly Dictionary<string, (string en, string ro)> Strings = new()
    {
        ["colName"] = ("Name", "Nume"), ["colExt"] = ("Ext", "Ext"),
        ["colSize"] = ("Size", "Mărime"), ["colDate"] = ("Date", "Data"),
        ["noFolder"] = ("Folder does not exist: {0}", "Folderul nu există: {0}"),
        ["status"] = ("{0} selected ({1})   |   {2} files, {3} folders", "{0} marcate ({1})   |   {2} fișiere, {3} foldere"),
        ["statusNone"] = ("{0} files, {1} folders", "{0} fișiere, {1} foldere"),
        ["menuSelection"] = ("Select", "Marcare"), ["cmdSelectAll"] = ("Select all", "Marchează tot"), ["cmdSelectNone"] = ("Unselect all", "Demarchează tot"),
        ["cmdSelectExt"] = ("Select same extension", "Marchează aceeași extensie"),
        ["optRightMarks"] = ("Right-click selects files (hold for menu)", "Clic dreapta marchează (ținut apăsat = meniu)"),
        ["clipCut"] = ("Cut", "Decupează"), ["clipCopy"] = ("Copy", "Copiază"), ["clipPaste"] = ("Paste", "Lipește"),
        ["cmdNewFile"] = ("New file…", "Fișier nou…"), ["newFilePrompt"] = ("File name:", "Numele fișierului:"), ["newFileDefault"] = ("new.txt", "nou.txt"),
        ["goPath"] = ("Type a path…", "Scrie o cale…"), ["menuHelp"] = ("Help", "Ajutor"), ["helpTitle"] = ("Shortcuts and mouse", "Scurtături și mouse"),
        ["helpMark"] = ("Selecting files", "Marcarea fișierelor"), ["helpCmds"] = ("Commands", "Comenzi"),
        ["hRight"] = ("Right-click", "Clic dreapta"), ["hRightT"] = ("Select or unselect a file", "Marchează sau demarchează un fișier"),
        ["hDrag"] = ("Right-click and drag", "Clic dreapta și tragi"), ["hDragT"] = ("Select every file you pass over", "Marchează toate fișierele peste care treci"),
        ["hHold"] = ("Hold right button", "Ții apăsat clic dreapta"), ["hHoldT"] = ("Open the menu", "Deschide meniul"),
        ["hCtrl"] = ("Ctrl+click", "Ctrl+clic"), ["hShift"] = ("Shift+click", "Shift+clic"), ["hShiftT"] = ("Select everything from the cursor to here", "Marchează tot de la cursor până aici"),
        ["hIns"] = ("Insert, Shift+↓", "Insert, Shift+↓"), ["hInsT"] = ("Select or unselect and move down", "Marchează sau demarchează și coboară"),
        ["hSpace"] = ("Space", "Space"), ["hSpaceT"] = ("Select or unselect; shows the size of a folder", "Marchează sau demarchează; arată mărimea folderului"),
        ["free"] = ("{0} free of {1}", "{0} liberi din {1}"),

        ["menuFile"] = ("File", "Fișier"), ["menuRefresh"] = ("Refresh", "Reîmprospătare"), ["menuExit"] = ("Exit", "Ieșire"),
        ["menuCommands"] = ("Commands", "Comenzi"), ["menuSearch"] = ("Search files...", "Căutare fișiere..."),
        ["menuMultiRename"] = ("Multi-rename...", "Redenumire în masă..."),
        ["menuPack"] = ("Pack to zip...", "Împachetare în zip..."), ["menuUnpack"] = ("Unpack zip", "Despachetare zip"),
        ["menuCompare"] = ("Compare folders", "Comparare foldere"), ["menuLang"] = ("Language", "Limbă"), ["menuTheme"] = ("Theme", "Temă"),
        ["theme_light"] = ("Light", "Luminos"), ["theme_dark"] = ("Dark", "Întunecat"),
        ["theme_nord"] = ("Nord", "Nord"), ["theme_nordnight"] = ("Nord Night", "Nord Night"), ["theme_tokyo"] = ("Tokyo Night", "Tokyo Night"),
        ["theme_maclight"] = ("macOS Light", "macOS Luminos"), ["theme_macdark"] = ("macOS Dark", "macOS Întunecat"),
        ["menuView"] = ("View", "Vizualizare"),
        ["menuGo"] = ("Go", "Navigare"), ["menuTabs"] = ("Tabs", "Taburi"),
        ["tabNew"] = ("New tab", "Tab nou"), ["tabClose"] = ("Close tab", "Închide tabul"),
        ["tabNext"] = ("Next tab", "Tabul următor"), ["tabPrev"] = ("Previous tab", "Tabul anterior"),
        ["goBack"] = ("Back", "Înapoi"), ["goForward"] = ("Forward", "Înainte"), ["goUp"] = ("Up one level", "Un nivel mai sus"),
        ["goFilter"] = ("Filter list...", "Filtrare listă..."), ["filterLabel"] = ("Filter:", "Filtru:"),
        ["cmdFolderSizes"] = ("Calculate folder sizes", "Calculează mărimea folderelor"),
        ["cmdCopyPath"] = ("Copy path", "Copiază calea"), ["cmdTerminal"] = ("Open terminal here", "Deschide terminal aici"),
        ["cmdReveal"] = ("Show in Explorer", "Arată în Explorer"),
        ["ctxOpen"] = ("Open", "Deschide"), ["ctxEdit"] = ("Edit", "Editare"), ["ctxProps"] = ("Properties", "Proprietăți"),
        ["ctxCopy"] = ("Copy to other panel", "Copiază în celălalt panou"), ["ctxMove"] = ("Move to other panel", "Mută în celălalt panou"),
        ["ctxRename"] = ("Rename", "Redenumire"), ["ctxDelete"] = ("Delete", "Ștergere"), ["ctxNewFolder"] = ("New folder", "Folder nou"),
        ["viewDetails"] = ("Details", "Detalii"), ["viewList"] = ("List", "Listă"), ["viewIcons"] = ("Large icons", "Pictograme mari"),
        ["sortName"] = ("Sort by name", "Sortare după nume"), ["sortExt"] = ("Sort by extension", "Sortare după extensie"),
        ["sortSize"] = ("Sort by size", "Sortare după mărime"), ["sortDate"] = ("Sort by date", "Sortare după dată"),
        ["menuPreview"] = ("Preview pane", "Panou de previzualizare"),
        ["menuBookmarks"] = ("Bookmarks", "Favorite"), ["bmAdd"] = ("Add current folder...", "Adaugă folderul curent..."),
        ["bmManage"] = ("Manage bookmarks...", "Administrare favorite..."), ["bmNone"] = ("(no bookmarks)", "(niciun favorit)"),
        ["bmAddTitle"] = ("Add bookmark", "Adăugare favorit"), ["bmAddPrompt"] = ("Bookmark name:", "Nume favorit:"),
        ["bmExists"] = ("This folder is already in your bookmarks.", "Acest folder este deja în favorite."),
        ["bmMissing"] = ("The folder no longer exists: {0}", "Folderul nu mai există: {0}"),
        ["bmManageTitle"] = ("Manage bookmarks", "Administrare favorite"),
        ["bmRename"] = ("Rename", "Redenumire"), ["bmRemove"] = ("Remove", "Șterge"),
        ["bmUp"] = ("Move up", "Mută sus"), ["bmDown"] = ("Move down", "Mută jos"), ["bmClose"] = ("Close", "Închide"),
        ["prevFolder"] = ("Folder", "Folder"), ["prevItems"] = ("{0} items", "{0} elemente"),
        ["prevEmpty"] = ("(empty file)", "(fișier gol)"),
        ["prevHex"] = ("binary file, hex dump of the first 1 KB", "fișier binar, dump hex pentru primul 1 KB"),
        ["prevTruncated"] = ("showing first 64 KB", "se afișează primii 64 KB"), ["theme_blue"] = ("Classic Blue", "Albastru clasic"),

        ["btnRename"] = ("F2 Rename", "F2 Redenumire"), ["btnView"] = ("F3 View", "F3 Vizualizare"),
        ["btnEdit"] = ("F4 Edit", "F4 Editare"), ["btnCopy"] = ("F5 Copy", "F5 Copiere"),
        ["btnMove"] = ("F6 Move", "F6 Mutare"), ["btnNewFolder"] = ("F7 New folder", "F7 Folder nou"),
        ["btnDelete"] = ("F8 Delete", "F8 Ștergere"), ["btnExit"] = ("F10 Exit", "F10 Ieșire"),

        ["sameFolder"] = ("Source and destination are the same folder.", "Sursa și destinația sunt același folder."),
        ["items"] = ("{0} items", "{0} elemente"),
        ["copyAsk"] = ("Copy {0}\nto {1} ?", "Copiezi {0}\nîn {1} ?"), ["moveAsk"] = ("Move {0}\nto {1} ?", "Muți {0}\nîn {1} ?"),
        ["copyTitle"] = ("Copy", "Copiere"), ["moveTitle"] = ("Move", "Mutare"),
        ["selfCopy"] = ("You cannot copy \"{0}\" into itself.", "Nu poți copia \"{0}\" în el însuși."),
        ["selfMove"] = ("You cannot move \"{0}\" into itself.", "Nu poți muta \"{0}\" în el însuși."),
        ["deleteAsk"] = ("Move {0} to the Recycle Bin?", "Muți {0} în Coșul de reciclare?"),
        ["deleteTitle"] = ("Delete", "Ștergere"),
        ["newFolderTitle"] = ("New folder", "Folder nou"), ["newFolderPrompt"] = ("Folder name:", "Numele folderului:"),
        ["renameTitle"] = ("Rename", "Redenumire"), ["renamePrompt"] = ("New name:", "Nume nou:"),
        ["zipTitle"] = ("Pack to zip", "Împachetare zip"),
        ["zipPrompt"] = ("Archive name (created in the other panel):", "Nume arhivă (se creează în panoul celălalt):"),
        ["zipExists"] = ("The archive already exists. Replace it?", "Arhiva există deja. O înlocuiesc?"),
        ["zipDefault"] = ("archive", "arhiva"),
        ["unzipNone"] = ("Select one or more .zip archives.", "Marchează una sau mai multe arhive .zip."),
        ["unzipAsk"] = ("Unpack {0} archive(s) to {1} (one subfolder per archive)?", "Despachetez {0} arhivă(e) în {1} (câte un subfolder pentru fiecare)?"),
        ["unzipTitle"] = ("Unpack", "Despachetare"),
        ["menuConnect"] = ("Connect to server (FTP/SFTP)…", "Conectare la server (FTP/SFTP)…"), ["menuDisconnect"] = ("Disconnect", "Deconectare"),
        ["connTitle"] = ("Connect to server", "Conectare la server"), ["connSaved"] = ("Saved connections", "Conexiuni salvate"),
        ["connProtocol"] = ("Protocol", "Protocol"), ["connPort"] = ("Port", "Port"), ["connHost"] = ("Server", "Server"),
        ["connUser"] = ("User", "Utilizator"), ["connPassword"] = ("Password (never saved)", "Parolă (nu se salvează)"),
        ["connKey"] = ("SFTP private key file (optional)", "Fișier cheie privată SFTP (opțional)"),
        ["connAcceptCert"] = ("Accept an untrusted FTPS certificate", "Acceptă un certificat FTPS nesigur"),
        ["connSave"] = ("Save", "Salvează"), ["connConnect"] = ("Connect", "Conectare"),
        ["hostKeyNew"] = ("The server {0} is not known yet.\n\nKey type: {1}\nFingerprint: {2}\n\nTrust this server and continue?", "Serverul {0} nu este cunoscut încă.\n\nTip cheie: {1}\nAmprentă: {2}\n\nAi încredere în acest server și continui?"),
        ["hostKeyChanged"] = ("WARNING: the key of {0} has changed. Someone may be intercepting the connection. Connection refused.", "ATENȚIE: cheia serverului {0} s-a schimbat. Cineva ar putea intercepta conexiunea. Conexiune refuzată."),
        ["xferConflict"] = ("{0} item(s) already exist at the destination.\n\nYes = overwrite, No = skip them, Cancel = stop.", "{0} element(e) există deja la destinație.\n\nDa = suprascrie, Nu = sari peste ele, Anulare = oprește."),
        ["xferBadName"] = ("Refused: the server sent a name that is not a valid file name on Windows: \"{0}\"", "Refuzat: serverul a trimis un nume care nu este un nume de fișier valid în Windows: \"{0}\""),
        ["xferFailed"] = ("The FTP transfer failed: {0}", "Transferul FTP a eșuat: {0}"),
        ["xferUpload"] = ("Uploading…", "Se încarcă…"), ["xferDownload"] = ("Downloading…", "Se descarcă…"),
        ["xferDelete"] = ("Deleting…", "Se șterge…"), ["xferOpen"] = ("Fetching file…", "Se aduce fișierul…"),
        ["deleteAskRemote"] = ("Permanently delete {0} from the server? This cannot be undone.", "Ștergi definitiv {0} de pe server? Nu se poate anula."),
        ["remoteBoth"] = ("Copying directly between two servers is not supported. Download to a local folder first.", "Copierea directă între două servere nu e suportată. Descarcă mai întâi într-un folder local."),
        ["remoteUnsupported"] = ("This command works only on local folders.", "Această comandă funcționează doar pe foldere locale."),
        ["menuSync"] = ("Synchronize folders…", "Sincronizare foldere…"), ["syncTitle"] = ("Synchronize folders", "Sincronizare foldere"),
        ["syncSubdirs"] = ("Include subfolders", "Include subfolderele"), ["syncCompare"] = ("Compare", "Compară"),
        ["syncRun"] = ("Synchronize", "Sincronizează"), ["syncColFile"] = ("File", "Fișier"), ["syncColLeft"] = ("Left", "Stânga"),
        ["syncColRight"] = ("Right", "Dreapta"), ["syncColAction"] = ("Copy", "Copiere"),
        ["syncNothing"] = ("The folders are identical.", "Folderele sunt identice."),
        ["syncCount"] = ("{0} of {1} differences selected, {2} identical. Click the arrow to change direction.", "{0} din {1} diferențe selectate, {2} identice. Apasă săgeata ca să schimbi direcția."),
        ["syncAsk"] = ("Copy {0} file(s)? Nothing is ever deleted.", "Copiezi {0} fișier(e)? Nu se șterge nimic niciodată."),
        ["ctxShell"] = ("More options (Windows menu)…", "Mai multe opțiuni (meniul Windows)…"),
                ["mrSecMasks"] = ("Masks", "Măști"), ["mrSecFind"] = ("Find and replace", "Caută și înlocuiește"),
        ["mrSecCounter"] = ("Counter", "Contor"), ["mrSecClean"] = ("Case and cleanup", "Majuscule și curățare"),
        ["mrNameMask"] = ("Name mask", "Mască nume"), ["mrExtMask"] = ("Extension mask", "Mască extensie"),
        ["mrFind"] = ("Find", "Caută"), ["mrRepl"] = ("Replace with", "Înlocuiește cu"),
        ["mrStart"] = ("Start at", "Începe de la"), ["mrStep"] = ("Step", "Pas"), ["mrDigits"] = ("Digits", "Cifre"),
        ["mrRegex"] = ("Regular expression", "Expresie regulată"), ["mrMatchCase"] = ("Match case", "Diferențiază majusculele"),
        ["mrCase"] = ("Name case", "Majuscule nume"), ["mrExtCase"] = ("Extension case", "Majuscule extensie"),
        ["mrCaseNone"] = ("Unchanged", "Neschimbat"), ["mrCaseLower"] = ("lowercase", "litere mici"), ["mrCaseUpper"] = ("UPPERCASE", "LITERE MARI"),
        ["mrCaseTitle"] = ("Title Case", "Prima Literă Mare"), ["mrCaseSentence"] = ("Sentence case", "Prima literă mare, restul mici"),
        ["mrSpaces"] = ("Spaces to _", "Spații în _"), ["mrDiacritics"] = ("Remove diacritics (ă→a)", "Elimină diacriticele (ă→a)"), ["mrTrim"] = ("Trim extra spaces", "Elimină spațiile în plus"),
        ["mrColOld"] = ("Current name", "Nume curent"), ["mrColNew"] = ("New name", "Nume nou"), ["mrColStatus"] = ("Status", "Stare"),
        ["mrCount"] = ("{0} of {1} will be renamed. Ctrl+Z undoes the last batch.", "{0} din {1} vor fi redenumite. Ctrl+Z anulează ultimul lot."),
        ["mrBadRegex"] = ("Invalid regular expression", "Expresie regulată invalidă"),
        ["mrTok_N"] = ("Name ([N2-5] = characters 2 to 5)", "Nume ([N2-5] = caracterele 2 până la 5)"), ["mrTok_E"] = ("Extension", "Extensie"),
        ["mrTok_C"] = ("Counter", "Contor"), ["mrTok_P"] = ("Parent folder name", "Numele folderului părinte"),
        ["mrTok_D"] = ("Modified date (yyyy-MM-dd)", "Data modificării (aaaa-LL-zz)"), ["mrTok_T"] = ("Modified time (HHmmss)", "Ora modificării (HHmmss)"),
        ["mrTok_Y"] = ("Modified year", "Anul modificării"),
        ["mrUndoNone"] = ("There is no rename to undo.", "Nu există nicio redenumire de anulat."),
        ["mrUndoAsk"] = ("Undo the last batch rename ({0} items)?", "Anulezi ultima redenumire în masă ({0} elemente)?"),
        ["cmdUndoRename"] = ("Undo last batch rename", "Anulează ultima redenumire în masă"),
        ["cmdSelectMask"] = ("Select by mask…", "Marchează după mască…"), ["cmdDeselectMask"] = ("Deselect by mask…", "Demarchează după mască…"),
        ["cmdInvert"] = ("Invert selection", "Inversează marcajele"), ["maskTitle"] = ("Mask", "Mască"),
        ["maskPrompt"] = ("Mask (e.g. *.jpg;*.png):", "Mască (ex. *.jpg;*.png):"),
        ["cmdSwap"] = ("Swap panels", "Schimbă panourile"), ["cmdEqual"] = ("Same folder in both panels", "Același folder în ambele panouri"),
        ["cmdChecksum"] = ("Checksum (SHA-256, MD5…)…", "Sumă de control (SHA-256, MD5…)…"),
        ["csTitle"] = ("Checksum", "Sumă de control"), ["csAlgo"] = ("Algorithm", "Algoritm"), ["csCopy"] = ("Copy", "Copiază"),
        ["csNone"] = ("Select one or more files.", "Selectează unul sau mai multe fișiere."),
        ["cmdToggleHidden"] = ("Hide / unhide selected", "Ascunde / arată elementele selectate"),
        ["cmdShowHidden"] = ("Show hidden files", "Arată fișierele ascunse"),
        ["cmdPalette"] = ("Command palette…", "Paleta de comenzi…"),
        ["tipHidden"] = ("Hide / unhide (Hidden attribute)", "Ascunde / arată (atributul Hidden)"),
        ["ctxHide"] = ("Hide / unhide", "Ascunde / arată"),
["close"] = ("Close", "Închide"), ["ok"] = ("OK", "OK"), ["cancel"] = ("Cancel", "Anulare"),

        ["searchTitle"] = ("Search in {0}", "Căutare în {0}"),
        ["lblMask"] = ("Name (e.g. *.pdf; *.txt):", "Nume (ex. *.pdf; *.txt):"),
        ["lblText"] = ("Text in content (optional):", "Text în conținut (opțional):"),
        ["btnSearch"] = ("Search", "Caută"), ["btnStop"] = ("Stop", "Stop"),
        ["searching"] = ("Searching...", "Se caută..."), ["foundProgress"] = ("{0} found...", "{0} găsite..."),
        ["searchDone"] = ("Done: {0} found.", "Gata: {0} găsite."), ["searchStopped"] = ("Stopped: {0} found.", "Oprit: {0} găsite."),

        ["mrTitle"] = ("Multi-rename", "Redenumire în masă"),
        
        
        
        
        ["mrApply"] = ("Rename", "Redenumește"),
        ["mrInvalid"] = ("invalid name", "nume invalid"), ["mrDup"] = ("duplicate name", "nume duplicat"),
        ["mrExists"] = ("already exists", "există deja"),
    };
}
