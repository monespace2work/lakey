Imports System.Windows.Threading
Imports System.Data
Imports System.Data.SQLite
Public Class usercClientsSite
    Public iConnxStr As String
    Public LocalConnxStr As String
    Dim ChangeYN As Boolean = False
    Dim iActif As Boolean = True
    Dim iInActif As Boolean = False
    Dim AffActif As Boolean = True
    Dim RefCrt As Integer = 0
    Dim inputTimer As DispatcherTimer
    Dim iFormLoaded As Boolean = False
    Dim iCbxSiteName As New ComboBox
    Dim NewData As Boolean = True
    Dim NewNom As String = ""
    Dim retourDansMainWindow As Action
    Private selectedClientName As String
    Private startNewSiteOnOpen As Boolean
    Public Shared AfficheStat As Action
    Public Sub New(clb As Action, Optional clientName As String = Nothing, Optional startNewSite As Boolean = False)

        ' Cet appel est requis par le concepteur.
        InitializeComponent()

        ' Ajoutez une initialisation quelconque après l'appel InitializeComponent().
        retourDansMainWindow = clb
        selectedClientName = clientName
        startNewSiteOnOpen = startNewSite
    End Sub
    Private Sub UserControl_Loaded(sender As Object, e As RoutedEventArgs)
        DbPathGeneral = PaphBackUp()
        iConnxStr = "Data Source=" & DbPath & ";Version=3;"
        LocalConnxStr = $"Data Source={DbPath};Version=3;"
        InialiseLoad()
        If Not String.IsNullOrWhiteSpace(selectedClientName) Then
            If Not CbxClient.Items.Contains(selectedClientName) Then
                MessageBox.Show("Le client sélectionné n'est pas disponible pour la gestion de ses sites.",
                                "Gestion des sites", MessageBoxButton.OK, MessageBoxImage.Warning)
            Else
                CbxClient.SelectedItem = selectedClientName
                Dim siteView As DataView = TryCast(DgClientSite.ItemsSource, DataView)
                If siteView IsNot Nothing Then
                    siteView.RowFilter = "Client = '" & selectedClientName.Replace("'", "''") & "'"
                    tblNbClientSiteActifs.Text = "Sites du client affichés : " & siteView.Count
                End If
                If startNewSiteOnOpen AndAlso CanAddDataOrdinary Then
                    stpSaisie.Visibility = Visibility.Visible
                    btnNewData.Visibility = Visibility.Collapsed
                End If
            End If
        End If
        ChangeYN = False
        inputTimer = New DispatcherTimer()
        inputTimer.Interval = TimeSpan.FromSeconds(3)
        AddHandler inputTimer.Tick, AddressOf OnInputTimerElapsed
        elpStatus.Visibility = Visibility.Collapsed
    End Sub
    Private Sub OnInputTimerElapsed(sender As Object, e As EventArgs)
        inputTimer.Stop()
        Dispatcher.Invoke(Sub() SearchData(BtnDataSearch.Text))
    End Sub

    Sub InialiseLoad()
        elpStatus.Visibility = Visibility.Visible
        maj()
        Dim istr As String = " SELECT s.NomSite, s.Actif, s.Localisation,s.AdressSite as Adresse, s.Duree, s.TypeSite as Type, s.RespSite as Responsable, format(s.DateCreation) as DateCreation, format(s.DateFermeture) as DateFermeture, s.Client, s.Observations,s.IdSite  "
        istr += " from siteaffectation s "
        istr += " where S.NomSite like '%' and s.Actif=1"
        istr += " order by s.Actif desc,S.NomSite "
        DgClientSite.ItemsSource = LoadDataTable(istr, LocalConnxStr).DefaultView
        tblNbClientSiteActifs.Text = "Nombre de sites actifs: " & DirectCast(DgClientSite.ItemsSource, System.Data.DataView).Count & " | Nombre de sites fermés: " & MayStatVal("select count(*) from siteaffectation where Actif=0 ", LocalConnxStr)

        FilmyCbx("select c.NomClient from client c where c.Actif=1 order by c.Favorit desc,c.NomClient", CbxClient, LocalConnxStr)
        FilmyCbx("select lower(s.NomSite) from siteaffectation s ", iCbxSiteName, LocalConnxStr)
        FilmyCbx("select t.TypeSite from typesite t where t.Actif=1 order by t.Favorit desc,t.TypeSite desc", CbxTypeSite, LocalConnxStr)
        FilmyCbx("select d.Duree from dureerotation d where d.Actif=1 order by d.Favorit desc,d.Duree ", CbxDuree, LocalConnxStr)
        RefCrt = MayStatVal("select max(c.IdSite) from siteaffectation c", LocalConnxStr) + 1
        'MsgBox(RefCrt)
        dtpDebut.SelectedDate = Today
        dtpDebut.DisplayDateStart = DateCreationSociete
        dtpDebut.DisplayDateEnd = FinDuMois(Today.AddMonths(1))

        dtpDebutSearch.SelectedDate = DateCreationSociete 'CDate("01/01/" & Today.Year)
        dtpFinSearch.SelectedDate = Today
        iFormLoaded = True
        ChangeYN = False
        AfficheProfilUser()
        elpStatus.Visibility = Visibility.Collapsed
    End Sub

    Sub ResetValues()
        elpStatus.Visibility = Visibility.Visible

        btnSave.Content = "Enregistrer et fermer"
        btnSaveContinue.Content = "Enregistrer et ajouter un autre"
        btnDeleteAg.Visibility = Visibility.Collapsed
        AfficheStat?.Invoke()
        Dim istr As String = " SELECT s.NomSite, s.Actif, s.Localisation,s.AdressSite as Adresse, s.Duree, s.TypeSite as Type, s.RespSite as Responsable, format(s.DateCreation) as DateCreation, format(s.DateFermeture) as DateFermeture, s.Client, s.Observations,s.IdSite  "
        istr += " from siteaffectation s "
        istr += " where S.NomSite like '%' "
        istr += " order by s.Actif desc,S.NomSite "
        Dim siteData = LoadDataTable(istr, LocalConnxStr)
        DgClientSite.ItemsSource = siteData.DefaultView
        tblNbClientSiteActifs.Text = "Nombre de sites actifs: " & siteData.Select("Actif = 1").Length & " | Nombre de sites fermés: " & siteData.Select("Actif = 0").Length

        FilmyCbx("select lower(s.NomSite) from siteaffectation s ", iCbxSiteName, LocalConnxStr)
        RefCrt = MayStatVal("select max(c.IdSite) from siteaffectation c", LocalConnxStr) + 1

        dtpDebut.SelectedDate = Today
        'dtpDebut.DisplayDateStart = DateCreationSociete
        dtpDebut.DisplayDateEnd = FinDuMois(Today.AddMonths(1))

        tbxListeSite.Text = ""
        tbxListeSite.Visibility = Visibility.Collapsed
        TbxSite.Text = ""
        TbxSite.IsReadOnly = False
        CbxClient.IsReadOnly = False
        TbxReponsable.Text = ""
        TbxAdresse.Text = ""
        TbxVille.Text = ""
        TbxFin.Text = ""
        'TbxMontant.Text = ""
        'TbxNom.Text = ""
        TbxObs.Text = ""
        CbxTypeSite.SelectedIndex = -1
        CbxDuree.SelectedIndex = -1
        CbxClient.SelectedIndex = -1
        'CbxTypCrt.SelectedIndex = -1
        CltActif.IsChecked = True
        CltInActif.IsChecked = False
        iFormLoaded = False
        dtpDebutSearch.SelectedDate = DateCreationSociete 'CDate("01/01/" & Today.Year)
        dtpFinSearch.SelectedDate = Today


        ChangeYN = False
        iFormLoaded = True
        NewData = True
        AfficheProfilUser()
        elpStatus.Visibility = Visibility.Collapsed
    End Sub
    Sub CancelValues()
        elpStatus.Visibility = Visibility.Visible

        btnSave.Content = "Enregistrer et fermer"
        btnSaveContinue.Content = "Enregistrer et ajouter un autre"
        btnDeleteAg.Visibility = Visibility.Collapsed

        RefCrt = MayStatVal("select max(c.IdSite) from siteaffectation c", LocalConnxStr) + 1

        dtpDebut.SelectedDate = Today
        'dtpDebut.DisplayDateStart = DateCreationSociete
        dtpDebut.DisplayDateEnd = FinDuMois(Today.AddMonths(1))

        tbxListeSite.Text = ""
        tbxListeSite.Visibility = Visibility.Collapsed
        TbxSite.Text = ""
        TbxSite.IsReadOnly = False
        CbxClient.IsReadOnly = False
        TbxReponsable.Text = ""
        TbxAdresse.Text = ""
        TbxVille.Text = ""
        TbxFin.Text = ""
        'TbxMontant.Text = ""
        'TbxNom.Text = ""
        TbxObs.Text = ""
        CbxTypeSite.SelectedIndex = -1
        CbxDuree.SelectedIndex = -1
        CbxClient.SelectedIndex = -1
        'CbxTypCrt.SelectedIndex = -1
        AfficheProfilUser()

        NewData = True
        ChangeYN = False
        CltActif.IsChecked = True
        CltInActif.IsChecked = False
        iFormLoaded = True
        elpStatus.Visibility = Visibility.Collapsed
    End Sub

    Sub SearchData(KeyWord As String)
        elpStatus.Visibility = Visibility.Visible
        maj()
        Dim sufix As String = ""
        If KeyWord = "" Then
            'sufix = " and (c.Actif=1 and crt.FinContr>='" & Today.ToString("yyyy-MM-dd") & "')"
            If dtpDebutSearch.SelectedDate.HasValue And dtpFinSearch.SelectedDate.HasValue Then
                sufix += " and DateCreation>='" & dtpDebutSearch.SelectedDate.Value.ToString("yyyy-MM-dd") & "' and DateCreation<='" & dtpFinSearch.SelectedDate.Value.ToString("yyyy-MM-dd") & "'  "
            Else
                sufix += " and DateCreation>='" & CDate("01/01/" & Today.Year).ToString("yyyy-MM-dd") & "' and DateCreation<='" & Today.ToString("yyyy-MM-dd") & "'  "
            End If
        ElseIf KeyWord = "*" Or KeyWord = "%" Then
            KeyWord = "%"
            sufix = " "
            If dtpDebutSearch.SelectedDate.HasValue And dtpFinSearch.SelectedDate.HasValue Then
                sufix += " and DateCreation>='" & dtpDebutSearch.SelectedDate.Value.ToString("yyyy-MM-dd") & "' and DateCreation<='" & dtpFinSearch.SelectedDate.Value.ToString("yyyy-MM-dd") & "'  "
            Else
                sufix += " and DateCreation>='" & DateCreationSociete.ToString("yyyy-MM-dd") & "' and DateCreation<='" & Today.ToString("yyyy-MM-dd") & "'  "
            End If
        Else
            If dtpDebutSearch.SelectedDate.HasValue And dtpFinSearch.SelectedDate.HasValue Then
                sufix += " and DateCreation>='" & dtpDebutSearch.SelectedDate.Value.ToString("yyyy-MM-dd") & "' and DateCreation<='" & dtpFinSearch.SelectedDate.Value.ToString("yyyy-MM-dd") & "'  "
            Else
                sufix += " and DateCreation>='" & CDate("01/01/" & Today.Year).ToString("yyyy-MM-dd") & "' and DateCreation<='" & Today.ToString("yyyy-MM-dd") & "'  "
            End If
        End If
        Dim istr As String = "SELECT s.NomSite, s.Actif, s.Localisation,s.AdressSite as Adresse, s.Duree, s.TypeSite as Type, s.RespSite as Responsable, format(s.DateCreation) as DateCreation, format(s.DateFermeture) as DateFermeture, s.Client, s.Observations,s.IdSite  "
        istr += " from siteaffectation s "
        istr += " where "
        istr += " (s.NomSite like '%" & KeyWord & "%' "
        istr += " or s.Localisation like '%" & KeyWord & "%' "
        istr += " or s.AdressSite like '%" & KeyWord & "%' "
        istr += " or s.Duree like '%" & KeyWord & "%' "
        istr += " or s.TypeSite like '%" & KeyWord & "%' "
        istr += " or s.Client like '%" & KeyWord & "%' "
        istr += " or s.Observations like '%" & KeyWord & "%' "
        istr += " Or s.RespSite Like '%" & KeyWord & "%' )" & sufix
        If AffActif Then
            If iActif And Not iInActif Then
                istr += " and s.Actif=1"
            ElseIf Not iActif And iInActif Then
                istr += " and s.Actif=0"
            Else
                istr += " and s.Actif=2"
            End If

        End If
        istr += " ORDER BY s.Actif desc,S.NomSite "
        Dim siteData = LoadDataTable(istr, LocalConnxStr)
        DgClientSite.ItemsSource = siteData.DefaultView
        Dim itext As String = "Nombre de sites actifs : " & siteData.Select("Actif = 1").Length & " | Nombre de sites inactifs: " & siteData.Select("Actif = 0").Length
        itext += Environment.NewLine
        tblNbClientSiteActifs.Text = itext '"En cours de validité : " & MayStatVal("select count(*) from (" & istr & ") where Fin>='" & Today.ToString("yyyy-MM-dd") & "'") & " | Hors de validité : " & MayStatVal("select count(*) from (" & istr & ") where Fin<'" & Today.ToString("yyyy-MM-dd") & "'") & " | TOTAL: " & MayStatVal("select count(*) from (" & istr & ")")

        iFormLoaded = True
        elpStatus.Visibility = Visibility.Collapsed
    End Sub
    Function SaveNewSite() As Boolean
        SaveNewSite = False
        Dim istr As String = " insert into siteaffectation "
        istr += "(NomSite, Actif,Localisation,AdressSite, Duree, TypeSite, RespSite,DateCreation,DateFermeture, Client, Observations,IdSite)  "
        istr += " values ('" & Trim(Apost(TbxSite.Text)) & "', "
        istr += " " & ChbActif.IsChecked & ", "
        istr += " '" & Trim(Apost(TbxVille.Text)) & "', "
        istr += " '" & Trim(Apost(TbxAdresse.Text)) & "', "
        istr += " '" & Apost(CbxDuree.SelectedItem) & "', "
        istr += " '" & Apost(CbxTypeSite.SelectedItem) & "', "
        istr += " '" & Trim(Apost(TbxReponsable.Text)) & "', "
        istr += " '" & (dtpDebut.SelectedDate.Value).ToString("yyyy-MM-dd") & "', "
        istr += " '" & Trim(TbxFin.Text) & "', "
        istr += " '" & Apost(CbxClient.SelectedItem) & "', "
        istr += " '" & Trim(Apost(TbxObs.Text)) & "', "
        istr += " " & RefCrt & ")"
        If LocalModeBb Then MsgBox("Vous travaillez en MODE LOCAL ")
        SaveNewSite = SaveNewData(istr, iConnxStr)
        If SaveNewSite Then Joper("SaveNewSite for " & TbxSite.Text & " at " & RefCrt, iConnxStr)
    End Function

    Private Async Sub btnImportCsv_Click(sender As Object, e As RoutedEventArgs) Handles btnImportCsv.Click
        Dim dialog As New Microsoft.Win32.OpenFileDialog With {
            .Title = "Importer des sites clients depuis un fichier CSV",
            .Filter = "Fichiers CSV (*.csv)|*.csv|Tous les fichiers (*.*)|*.*",
            .CheckFileExists = True,
            .Multiselect = False
        }
        If dialog.ShowDialog() <> True Then Return

        Try
            Dim table As DataTable = Nothing
            Dim hasHeader As Boolean = False
            Dim noHeaderColumns As String() = {
                "Client", "NomSite", "Localisation", "AdressSite", "Duree", "TypeSite",
                "RespSite", "DateCreation", "DateFermeture", "Observations", "Actif"
            }
            Try
                table = ReadCsvTable(dialog.FileName)
                hasHeader =
                    CsvHasColumn(table, "Client") AndAlso
                    CsvHasColumn(table, "NomSite") AndAlso
                    CsvHasColumn(table, "Localisation") AndAlso
                    CsvHasColumn(table, "AdressSite") AndAlso
                    CsvHasColumn(table, "Duree") AndAlso
                    CsvHasColumn(table, "TypeSite") AndAlso
                    CsvHasColumn(table, "RespSite") AndAlso
                    CsvHasColumn(table, "DateCreation") AndAlso
                    CsvHasColumn(table, "Actif")
            Catch ex As FormatException
                ' Un CSV sans en-tête peut être interprété comme des en-têtes invalides.
            End Try
            If Not hasHeader Then table = ReadCsvTable(dialog.FileName, noHeaderColumns, ";")

            If Not CsvHasColumn(table, "Client") OrElse
               Not CsvHasColumn(table, "NomSite") OrElse
               Not CsvHasColumn(table, "Localisation") OrElse
               Not CsvHasColumn(table, "AdressSite") OrElse
               Not CsvHasColumn(table, "Duree") OrElse
               Not CsvHasColumn(table, "TypeSite") OrElse
               Not CsvHasColumn(table, "RespSite") OrElse
               Not CsvHasColumn(table, "DateCreation") OrElse
               Not CsvHasColumn(table, "Actif") Then
                Throw New FormatException("Colonnes obligatoires : Client, NomSite, Localisation, AdressSite, Duree, TypeSite, RespSite, DateCreation et Actif.")
            End If
            If table.Rows.Count = 0 Then
                MessageBox.Show("Le fichier CSV ne contient aucune donnée à importer.", "Import CSV", MessageBoxButton.OK, MessageBoxImage.Information)
                Return
            End If
            If MessageBox.Show(
                "Importer " & table.Rows.Count & " site(s) client ? Toute l'opération sera annulée si une ligne est invalide ou en doublon.",
                "Confirmation de l'import CSV",
                MessageBoxButton.YesNo,
                MessageBoxImage.Question) <> MessageBoxResult.Yes Then Return

            elpStatus.Visibility = Visibility.Visible
            Await Task.Run(Sub() ImportClientSitesCsv(table, hasHeader, dialog.FileName))
            If Not LocalModeBb Then NotifyGeneralDatabaseChanged()
            Await RefreshAfterDatabaseMutationAsync(Sub() ResetValues())
            MessageBox.Show(table.Rows.Count & " site(s) client importé(s) avec succès.", "Import CSV", MessageBoxButton.OK, MessageBoxImage.Information)
        Catch ex As Exception
            MessageBox.Show("L'import CSV des sites clients a échoué : " & ex.Message, "Import CSV", MessageBoxButton.OK, MessageBoxImage.Error)
        Finally
            elpStatus.Visibility = Visibility.Collapsed
        End Try
    End Sub

    Private Sub ImportClientSitesCsv(table As DataTable, hasHeader As Boolean, Optional importFilePath As String = "")
        Using connection As New SQLiteConnection(ResolveMainDatabaseConnectionString(iConnxStr, True))
            connection.Open()
            Using transaction As SQLiteTransaction = connection.BeginTransaction()
                Dim nextId As Integer
                Using command As New SQLiteCommand("SELECT COALESCE(MAX(IdSite), 0) + 1 FROM siteaffectation", connection, transaction)
                    nextId = Convert.ToInt32(command.ExecuteScalar())
                End Using

                Dim existingSites As Dictionary(Of String, String) =
                    LoadCsvLookup(connection, transaction, "SELECT NomSite FROM siteaffectation", "NomSite", "NomSite")
                Dim activeClients As Dictionary(Of String, String) =
                    LoadCsvLookup(connection, transaction, "SELECT NomClient FROM Client WHERE Actif = 1", "NomClient", "NomClient")
                Dim activeSiteTypes As Dictionary(Of String, String) =
                    LoadCsvLookup(connection, transaction, "SELECT TypeSite FROM typesite WHERE Actif = 1", "TypeSite", "TypeSite")
                Dim activeDurations As Dictionary(Of String, String) =
                    LoadCsvLookup(connection, transaction, "SELECT Duree FROM dureerotation WHERE Actif = 1", "Duree", "Duree")
                Dim importedSites As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)

                For index As Integer = 0 To table.Rows.Count - 1
                    Dim row As DataRow = table.Rows(index)
                    Dim rowNumber As Integer = index + If(hasHeader, 2, 1)
                    Dim clientInput As String = CsvValue(row, "Client")
                    Dim siteName As String = CsvValue(row, "NomSite")
                    Dim location As String = CsvValue(row, "Localisation")
                    Dim address As String = CsvValue(row, "AdressSite")
                    Dim duration As String = CsvValue(row, "Duree")
                    Dim siteType As String = CsvValue(row, "TypeSite")
                    Dim manager As String = CsvValue(row, "RespSite")
                    Dim creationDate As DateTime = CsvDateValue(CsvValue(row, "DateCreation"), rowNumber, "DateCreation")
                    Dim closingDateText As String = CsvValue(row, "DateFermeture")
                    Dim observations As String = CsvValue(row, "Observations")
                    Dim isActive As Boolean = CsvBooleanValue(CsvValue(row, "Actif"), rowNumber, "Actif")

                    If siteName.Length <= 3 OrElse location.Length <= 1 OrElse address.Length <= 1 OrElse
                       manager.Length <= 2 OrElse String.IsNullOrWhiteSpace(clientInput) OrElse
                       String.IsNullOrWhiteSpace(duration) OrElse String.IsNullOrWhiteSpace(siteType) Then
                        Throw New FormatException("Ligne " & rowNumber & " : client, site, localisation, adresse, durée, type et responsable doivent être renseignés.")
                    End If

                    Dim clientName As String = Nothing
                    If Not activeClients.TryGetValue(clientInput, clientName) Then
                        Throw New InvalidOperationException("Ligne " & rowNumber & " : client actif introuvable (« " & clientInput & " »).")
                    End If
                    Dim canonicalSiteType As String = Nothing
                    If Not activeSiteTypes.TryGetValue(siteType, canonicalSiteType) Then
                        Throw New InvalidOperationException("Ligne " & rowNumber & " : type de site inactif ou inconnu (« " & siteType & " »).")
                    End If
                    Dim canonicalDuration As String = Nothing
                    If Not activeDurations.TryGetValue(duration, canonicalDuration) Then
                        Throw New InvalidOperationException("Ligne " & rowNumber & " : durée inactive ou inconnue (« " & duration & " »).")
                    End If

                    Dim closingDate As DateTime? = Nothing
                    If closingDateText.Length > 0 Then
                        closingDate = CsvDateValue(closingDateText, rowNumber, "DateFermeture")
                        If closingDate.Value < creationDate Then
                            Throw New FormatException("Ligne " & rowNumber & " : la date de fermeture précède la date de création.")
                        End If
                    End If
                    If existingSites.ContainsKey(siteName) OrElse Not importedSites.Add(siteName) Then
                        Throw New InvalidOperationException("Ligne " & rowNumber & " : le site « " & siteName & " » existe déjà.")
                    End If

                    Dim closingValue As Object = DBNull.Value
                    If closingDate.HasValue Then closingValue = closingDate.Value.ToString("yyyy-MM-dd")
                    Using command As New SQLiteCommand(
                        "INSERT INTO siteaffectation (NomSite, Actif, Localisation, AdressSite, Duree, TypeSite, RespSite, DateCreation, DateFermeture, Client, Observations, IdSite) " &
                        "VALUES (@name, @active, @location, @address, @duration, @type, @manager, @created, @closed, @client, @observations, @id)",
                        connection,
                        transaction)
                        command.Parameters.AddWithValue("@name", siteName)
                        command.Parameters.AddWithValue("@active", isActive)
                        command.Parameters.AddWithValue("@location", location)
                        command.Parameters.AddWithValue("@address", address)
                        command.Parameters.AddWithValue("@duration", canonicalDuration)
                        command.Parameters.AddWithValue("@type", canonicalSiteType)
                        command.Parameters.AddWithValue("@manager", manager)
                        command.Parameters.AddWithValue("@created", creationDate.ToString("yyyy-MM-dd"))
                        command.Parameters.AddWithValue("@closed", closingValue)
                        command.Parameters.AddWithValue("@client", clientName)
                        command.Parameters.AddWithValue("@observations", observations)
                        command.Parameters.AddWithValue("@id", nextId)
                        command.ExecuteNonQuery()
                    End Using
                    nextId += 1
                Next

                JoperInTransaction(connection, transaction,
                                   "Import CSV sites clients : " & table.Rows.Count & " ligne(s)" & If(String.IsNullOrWhiteSpace(importFilePath), "", " depuis " & IO.Path.GetFileName(importFilePath)),
                                   "IMPORT", "Site", If(String.IsNullOrWhiteSpace(importFilePath), Nothing, IO.Path.GetFileName(importFilePath)),
                                   importFilePath)
                transaction.Commit()
            End Using
        End Using
    End Sub

    Function SaveModifCtr() As Boolean
        SaveModifCtr = False
        Dim istr As String = " update siteaffectation  set "
        'istr += "(IdHS, Agent, SiteHS, DateHS, NbFaction, Obs) values "
        istr += " NomSite='" & Trim(Apost(TbxSite.Text)) & "', "
        istr += " Actif=" & ChbActif.IsChecked & ", "
        istr += " Localisation='" & Trim(Apost(TbxVille.Text)) & "', "
        istr += " AdressSite='" & Trim(Apost(TbxAdresse.Text)) & "', "
        istr += " Duree='" & Apost(CbxDuree.SelectedItem) & "', "
        istr += " TypeSite='" & Apost(CbxTypeSite.SelectedItem) & "', "
        istr += " RespSite='" & Trim(Apost(TbxReponsable.Text)) & "', "
        istr += " DateCreation='" & (dtpDebut.SelectedDate.Value).ToString("yyyy-MM-dd") & "', "
        If IsDate(TbxFin.Text) Then istr += " DateFermeture='" & CDate(TbxFin.Text).ToString("yyyy-MM-dd") & "', "
        istr += " Client='" & Apost(CbxClient.SelectedItem) & "', "
        istr += " Observations='" & Trim(Apost(TbxObs.Text)) & "'  "
        istr += " where IdSite=" & RefCrt & " "
        'MsgBox(istr)
        If LocalModeBb Then MsgBox("Vous travaillez en MODE LOCAL ")
        SaveModifCtr = SaveSiteModification(istr)
        If SaveModifCtr Then Joper("SaveModifSite for " & TbxSite.Text & " at " & RefCrt, iConnxStr)


    End Function

    Private Function SaveSiteModification(siteUpdate As String) As Boolean
        If Not CanPerformOfflineDatabaseAction("UPDATE", "Site") Then Return False
        Try
            Dim writeConnectionString As String = ResolveMainDatabaseConnectionString(iConnxStr, True)
            Using connection As New SQLiteConnection(writeConnectionString)
                connection.Open()
                Using transaction As SQLiteTransaction = connection.BeginTransaction()
                    Using command As New SQLiteCommand("PRAGMA defer_foreign_keys = ON", connection, transaction)
                        command.ExecuteNonQuery()
                    End Using

                    Using command As New SQLiteCommand(siteUpdate, connection, transaction)
                        command.ExecuteNonQuery()
                    End Using

                    If NewNom <> TbxSite.Text Then
                        Dim newSiteName As String = Apost(TbxSite.Text)
                        Dim oldSiteName As String = Apost(NewNom)
                        Dim siteNameUpdates As String() = {
                            "update Affectation set SiteAffect='" & newSiteName & "' where SiteAffect='" & oldSiteName & "'",
                            "update Affectation set SiteAffectPrecedent='" & newSiteName & "' where SiteAffectPrecedent='" & oldSiteName & "'",
                            "update Postes set NomSite='" & newSiteName & "' where NomSite='" & oldSiteName & "'",
                            "update sortie set SiteSortie='" & newSiteName & "' where SiteSortie='" & oldSiteName & "'",
                            "update HeureSup set SiteHS='" & newSiteName & "' where SiteHS='" & oldSiteName & "'"
                        }
                        For Each nameUpdate As String In siteNameUpdates
                            Using command As New SQLiteCommand(nameUpdate, connection, transaction)
                                command.ExecuteNonQuery()
                            End Using
                        Next
                    End If

                    If ChbActif.IsChecked = False Then
                        Using command As New SQLiteCommand("UPDATE Postes SET Actif = 0 WHERE NomSite = @site", connection, transaction)
                            command.Parameters.AddWithValue("@site", TbxSite.Text)
                            command.ExecuteNonQuery()
                        End Using
                    End If

                    transaction.Commit()
                End Using
            End Using
            If Not LocalModeBb Then NotifyGeneralDatabaseChanged()
            Return True
        Catch ex As Exception
            MsgBox(ex.Message)
            Return False
        End Try
    End Function

    Sub ActivSaveBtn()
        If NewData Then
            If CbxClient.SelectedIndex >= 0 And TbxSite.Text.Length > 3 Then
                If TbxReponsable.Text.Length > 2 And RefCrt > 0 And Not iCbxSiteName.Items.Contains(LCase(TbxSite.Text)) And TbxAdresse.Text.Length > 1 And TbxVille.Text.Length > 1 And CbxTypeSite.SelectedIndex >= 0 And CbxDuree.SelectedIndex >= 0 And dtpDebut.SelectedDate.HasValue Then ' AndAlso cbxSexe.Items.Contains(cbxSexe.SelectedItem) And CbxFonction.Items.Contains(CbxFonction.SelectedItem) And IsDate(dtpDateEmbauche.Text) And IsDate(dtpDateNaiss.Text) Then
                    btnSave.Visibility = Visibility.Visible
                    btnSaveContinue.Visibility = Visibility.Visible
                    'MsgBox("New")
                Else
                    btnSave.Visibility = Visibility.Collapsed
                    btnSaveContinue.Visibility = Visibility.Collapsed
                End If
            Else
                btnSave.Visibility = Visibility.Collapsed
                btnSaveContinue.Visibility = Visibility.Collapsed
            End If
            'MsgBox("New")
        Else

            'If TbxSite.Text.Length > 3 And TbxReponsable.Text.Length > 2 And RefCrt > 0 And TbxAdresse.Text.Length > 1 And TbxVille.Text.Length > 1 And CbxDuree.Items.Contains(CbxDuree.Text) And dtpDebut.SelectedDate.HasValue Then ' AndAlso cbxSexe.Items.Contains(cbxSexe.SelectedItem) And CbxFonction.Items.Contains(CbxFonction.SelectedItem) And IsDate(dtpDateEmbauche.Text) And IsDate(dtpDateNaiss.Text) Then
            'If CbxClient.Items.Contains(CbxClient.Text) And TbxSite.Text.Length > 3 And TbxReponsable.Text.Length > 2 And RefCrt > 0 And iCbxSiteName.Items.Contains(LCase(TbxSite.Text)) And TbxAdresse.Text.Length > 1 And TbxVille.Text.Length > 1 And CbxTypeSite.Items.Contains(CbxTypeSite.Text) And CbxDuree.Items.Contains(CbxDuree.Text) And dtpDebut.SelectedDate.HasValue Then ' AndAlso cbxSexe.Items.Contains(cbxSexe.SelectedItem) And CbxFonction.Items.Contains(CbxFonction.SelectedItem) And IsDate(dtpDateEmbauche.Text) And IsDate(dtpDateNaiss.Text) Then
            If NewNom <> TbxSite.Text Then
                If CbxClient.Items.Contains(CbxClient.Text) And TbxSite.Text.Length > 3 And TbxReponsable.Text.Length > 2 And RefCrt > 0 And (Not iCbxSiteName.Items.Contains(LCase(TbxSite.Text)) Or NewNom = TbxSite.Text) And TbxAdresse.Text.Length > 1 And TbxVille.Text.Length > 1 And CbxTypeSite.Items.Contains(CbxTypeSite.Text) And CbxDuree.Items.Contains(CbxDuree.Text) And dtpDebut.SelectedDate.HasValue Then
                    btnSave.Visibility = Visibility.Visible
                    btnSaveContinue.Visibility = Visibility.Visible
                    'MsgBox("modif")
                Else
                    btnSave.Visibility = Visibility.Collapsed
                    btnSaveContinue.Visibility = Visibility.Collapsed
                End If

            Else
                If CbxClient.Items.Contains(CbxClient.Text) And TbxSite.Text.Length > 3 And TbxReponsable.Text.Length > 2 And RefCrt > 0 And TbxAdresse.Text.Length > 1 And TbxVille.Text.Length > 1 And CbxTypeSite.Items.Contains(CbxTypeSite.Text) And CbxDuree.Items.Contains(CbxDuree.Text) And dtpDebut.SelectedDate.HasValue Then
                    btnSave.Visibility = Visibility.Visible
                    btnSaveContinue.Visibility = Visibility.Visible
                    'MsgBox("modif")
                Else
                    btnSave.Visibility = Visibility.Collapsed
                    btnSaveContinue.Visibility = Visibility.Collapsed
                End If

            End If
        End If
        ChangeYN = True

    End Sub
    Private Sub CbxClient_SelectionChanged(sender As Object, e As SelectionChangedEventArgs) Handles CbxClient.SelectionChanged
        SaisiCbx(sender, TblIndicationCbxClient)
        ActivSaveBtn()
        If CbxClient.SelectedIndex = -1 Then Exit Sub
        Dim itext As String = ListeSiteClient(CbxClient.SelectedItem)
        Dim iNb As Integer = itext.Length - 2
        If iNb > 0 Then tbxListeSite.Text = Left(itext, iNb)
        If itext = "" Then
            tbxListeSite.Text = ""
            tbxListeSite.Visibility = Visibility.Collapsed
        Else
            tbxListeSite.Visibility = Visibility.Visible
        End If
        TbxSite.Text = CbxClient.SelectedItem
    End Sub

    Private Sub btnNewData_Click(sender As Object, e As RoutedEventArgs) Handles btnNewData.Click
        stpSaisie.Visibility = Visibility.Visible
        btnNewData.Visibility = Visibility.Collapsed
    End Sub

    Private Sub btnAnnule_Click(sender As Object, e As RoutedEventArgs) Handles btnAnnule.Click
        If ChangeYN Then
            If MsgBox("ANNULER VRAIMENT ?", MsgBoxStyle.OkCancel, "ATTENTION") = MsgBoxResult.Ok Then
                CancelValues()
                stpSaisie.Visibility = Visibility.Collapsed
                btnNewData.Visibility = Visibility.Visible
            End If
        Else
            CancelValues()
            stpSaisie.Visibility = Visibility.Collapsed
            btnNewData.Visibility = Visibility.Visible
        End If
        btnDeleteAg.Visibility = Visibility.Collapsed
    End Sub

    Private Sub CbxTypeSite_SelectionChanged(sender As Object, e As SelectionChangedEventArgs) Handles CbxTypeSite.SelectionChanged
        SaisiCbx(sender, TblIndicationTypeSite)
        ActivSaveBtn()
    End Sub

    Private Sub CbxDuree_SelectionChanged(sender As Object, e As SelectionChangedEventArgs) Handles CbxDuree.SelectionChanged
        SaisiCbx(sender, TblIndicationDuree)
        ActivSaveBtn()
    End Sub

    Private Sub TbxSite_TextChanged(sender As Object, e As TextChangedEventArgs) Handles TbxSite.TextChanged
        'SaisiePremiereLettreMajusculeTbx(sender)
        SaisiTbx(sender, TblIndicationSite)
        ActivSaveBtn()
    End Sub

    Private Sub TbxReponsable_TextChanged(sender As Object, e As TextChangedEventArgs) Handles TbxReponsable.TextChanged
        SaisiePremiereLettreMajusculeTbx(sender)
        SaisiTbx(sender, TblIndicationResponsable)
        ActivSaveBtn()
    End Sub

    Private Sub TbxAdresse_TextChanged(sender As Object, e As TextChangedEventArgs) Handles TbxAdresse.TextChanged
        SaisiePremiereLettreMajusculeTbx(sender)
        SaisiTbx(sender, TblIndicationAdresse)
        ActivSaveBtn()
    End Sub

    Private Sub TbxVille_TextChanged(sender As Object, e As TextChangedEventArgs) Handles TbxVille.TextChanged
        SaisiePremiereLettreMajusculeTbx(sender)
        SaisiTbx(sender, TblIndicationVille)
        ActivSaveBtn()
    End Sub

    Private Sub TbxObs_TextChanged(sender As Object, e As TextChangedEventArgs) Handles TbxObs.TextChanged
        SaisiTbx(sender, TblIndicationObs)
        ActivSaveBtn()
    End Sub

    Private Async Sub btnSave_Click(sender As Object, e As RoutedEventArgs) Handles btnSave.Click
        If dtpDebut.SelectedDate.HasValue AndAlso dtpDebut.SelectedDate = Today Then
            If MsgBox("La date <" & dtpDebut.SelectedDate & "> est elle correcte ?", MsgBoxStyle.YesNo) = MsgBoxResult.No Then
                dtpDebut.Focus()
                Exit Sub
            End If
        End If
        If NewData Then
            If MsgBox("Enregister ces données ?", MsgBoxStyle.YesNo) = MsgBoxResult.Yes Then
                Try
                    If SaveNewSite() Then
                        MsgBox("Données enregistrer avec succès")
                        Await RefreshAfterDatabaseMutationAsync(Sub() ResetValues())
                        stpSaisie.Visibility = Visibility.Collapsed
                        btnNewData.Visibility = Visibility.Visible
                    Else
                        stpSaisie.Visibility = Visibility.Visible
                        btnNewData.Visibility = Visibility.Collapsed
                    End If

                Catch ex As Exception
                    MsgBox(ex.Message)
                End Try
            End If

        Else
            If SaveModifCtr() Then
                MsgBox("Données modifier avec succès")
                stpSaisie.Visibility = Visibility.Collapsed
                btnNewData.Visibility = Visibility.Visible
                Await RefreshAfterDatabaseMutationAsync(Sub() ResetValues())
            Else
                MsgBox("Erreur d'enregistrement")
                stpSaisie.Visibility = Visibility.Visible
                btnNewData.Visibility = Visibility.Collapsed
            End If
        End If
    End Sub

    Private Async Sub btnSaveContinue_Click(sender As Object, e As RoutedEventArgs) Handles btnSaveContinue.Click
        If dtpDebut.SelectedDate.HasValue AndAlso dtpDebut.SelectedDate = Today Then
            If MsgBox("La date <" & dtpDebut.SelectedDate & "> est elle correcte ?", MsgBoxStyle.YesNo) = MsgBoxResult.No Then
                dtpDebut.Focus()
                Exit Sub
            End If
        End If
        If NewData Then
            If MsgBox("Enregister ces données ?", MsgBoxStyle.YesNo) = MsgBoxResult.Yes Then
                Try
                    If SaveNewSite() Then
                        MsgBox("Données enregistrer avec succès")
                        Await RefreshAfterDatabaseMutationAsync(Sub() ResetValues())
                        'stpSaisie.Visibility = Visibility.Collapsed
                        'btnNewData.Visibility = Visibility.Visible
                    Else
                        'stpSaisie.Visibility = Visibility.Visible
                        'btnNewData.Visibility = Visibility.Collapsed
                    End If

                Catch ex As Exception
                    MsgBox(ex.Message)
                End Try
            End If

        Else
            If SaveModifCtr() Then
                MsgBox("Données modifier avec succès")
                'stpSaisie.Visibility = Visibility.Collapsed
                'btnNewData.Visibility = Visibility.Visible
                Await RefreshAfterDatabaseMutationAsync(Sub() ResetValues())
            Else
                MsgBox("Erreur d'enregistrement")
                'stpSaisie.Visibility = Visibility.Visible
                'btnNewData.Visibility = Visibility.Collapsed
            End If

        End If
    End Sub

    Private Sub BtnDataSearch_TextChanged(sender As Object, e As TextChangedEventArgs) Handles BtnDataSearch.TextChanged
        inputTimer.Stop()
        inputTimer.Start()
    End Sub

    Private Sub BtnDataSearch_KeyDown(sender As Object, e As KeyEventArgs) Handles BtnDataSearch.KeyDown
        If e.Key = Key.Enter Then
            inputTimer.Stop()
            SearchData(BtnDataSearch.Text)
        End If
    End Sub

    Private Sub dtpDebutSearch_SelectedDateChanged(sender As Object, e As SelectionChangedEventArgs) Handles dtpDebutSearch.SelectedDateChanged, dtpFinSearch.SelectedDateChanged
        If iFormLoaded Then
            If BtnDataSearch.Text = "" Then
                SearchData("*")
            Else
                SearchData(BtnDataSearch.Text)
            End If
        End If

    End Sub

    Private Sub DgClientSite_MouseDoubleClick(sender As Object, e As MouseButtonEventArgs) Handles DgClientSite.MouseDoubleClick
        Dim rowView As DataRowView = TryCast(DgClientSite.CurrentItem, DataRowView)
        LoadRowItems(rowView)
    End Sub
    Sub LoadRowItems(rowView As DataRowView)
        If rowView IsNot Nothing AndAlso rowView.Row.ItemArray.Length > 1 Then
            If iCbxSiteName.Items.Contains(LCase(rowView.Row.ItemArray(0).ToString)) Then
                'NomSite, Actif,Localisation,AdressSite, Duree, TypeSite, RespSite,DateCreation, Client, Observations,IdSite
                CbxClient.Text = rowView.Row.ItemArray(9).ToString
                TbxSite.Text = rowView.Row.ItemArray(0).ToString
                NewNom = rowView.Row.ItemArray(0).ToString
                'TbxSite.IsReadOnly = True
                ChbActif.IsChecked = rowView.Row.ItemArray(1).ToString
                TbxVille.Text = rowView.Row.ItemArray(2).ToString
                TbxAdresse.Text = rowView.Row.ItemArray(3).ToString
                CbxDuree.SelectedItem = rowView.Row.ItemArray(4).ToString
                CbxTypeSite.SelectedItem = rowView.Row.ItemArray(5).ToString
                TbxReponsable.Text = rowView.Row.ItemArray(6).ToString
                dtpDebut.SelectedDate = rowView.Row.ItemArray(7).ToString
                TbxFin.Text = rowView.Row.ItemArray(8).ToString
                'TbxDescript.Text = rowView.Row.ItemArray(9).ToString
                TbxObs.Text = rowView.Row.ItemArray(10).ToString
                RefCrt = rowView.Row.ItemArray(11).ToString

                stpSaisie.Visibility = Visibility.Visible
                btnDeleteAg.Visibility = Visibility.Visible
                NewData = False
                btnSave.Content = "Modifier et fermer"
                btnSaveContinue.Content = "Modifier et Continuer"
                btnDeleteAg.Visibility = Visibility.Visible
                btnNewData.Visibility = Visibility.Collapsed
                'MsgBox(NewData)
                CbxClient.IsEnabled = True
            Else
                TbxSite.IsReadOnly = False
                CbxClient.IsEnabled = False
                stpSaisie.Visibility = Visibility.Collapsed
                btnDeleteAg.Visibility = Visibility.Collapsed
                btnNewData.Visibility = Visibility.Visible
                NewData = True
                btnSave.Content = "Enregistrer et fermer"
                btnSaveContinue.Content = "Enregistrer et ajouter un autre"
                'MsgBox("new")
            End If
            'NewData = False

        End If
        AfficheProfilUser()
    End Sub

    Private Sub cmiModif_Click(sender As Object, e As RoutedEventArgs) Handles cmiModif.Click
        Dim rowView As DataRowView = TryCast(DgClientSite.CurrentItem, DataRowView)
        LoadRowItems(rowView)
    End Sub

    Private Sub cmiResume_Click(sender As Object, e As RoutedEventArgs) Handles cmiResume.Click
        Dim rowView As DataRowView = TryCast(DgClientSite.CurrentItem, DataRowView)
        If rowView Is Nothing Then Return

        Dim siteName As String = Convert.ToString(rowView("NomSite"))
        Dim status As String = "Inconnu"
        If Not Convert.IsDBNull(rowView("Actif")) Then
            status = If(Convert.ToBoolean(rowView("Actif")), "Actif", "Inactif")
        End If

        Dim summary As String =
            "Site : " & siteName & Environment.NewLine &
            "Client : " & Convert.ToString(rowView("Client")) & Environment.NewLine &
            "Statut : " & status & Environment.NewLine &
            "Localisation : " & Convert.ToString(rowView("Localisation")) & Environment.NewLine &
            "Adresse : " & Convert.ToString(rowView("Adresse")) & Environment.NewLine &
            "Durée : " & Convert.ToString(rowView("Duree")) & Environment.NewLine &
            "Type : " & Convert.ToString(rowView("Type")) & Environment.NewLine &
            "Responsable : " & Convert.ToString(rowView("Responsable")) & Environment.NewLine &
            "Date de création : " & Convert.ToString(rowView("DateCreation")) & Environment.NewLine &
            "Date de fermeture : " & Convert.ToString(rowView("DateFermeture")) & Environment.NewLine &
            "Observations : " & Convert.ToString(rowView("Observations"))
        MsgBox(summary, MsgBoxStyle.OkOnly, "SITE - " & UCase(siteName))
    End Sub

    Private Sub cmiClient_Click(sender As Object, e As RoutedEventArgs) Handles cmiClient.Click
        ShowSiteContextSummary("CLIENT", Function(rowView) ResumeClient(rowView("Client").ToString(), LocalConnxStr))
    End Sub

    Private Sub cmiPostes_Click(sender As Object, e As RoutedEventArgs) Handles cmiPostes.Click
        ShowSiteContextSummary("POSTES", Function(rowView) ListePosteSite(rowView("NomSite").ToString(), LocalConnxStr))
    End Sub

    Private Sub cmiAgents_Click(sender As Object, e As RoutedEventArgs) Handles cmiAgents.Click
        ShowSiteContextSummary("AGENTS AFFECTÉS", Function(rowView) ListeAgentSite(rowView("NomSite").ToString(), LocalConnxStr))
    End Sub

    Private Sub ShowSiteContextSummary(title As String, getSummary As Func(Of DataRowView, String))
        Dim rowView As DataRowView = TryCast(DgClientSite.CurrentItem, DataRowView)
        If rowView Is Nothing Then Return

        Dim siteName As String = rowView("NomSite").ToString()
        Dim summary As String = getSummary(rowView)
        If String.IsNullOrWhiteSpace(summary) Then summary = "Aucun élément affecté."
        MsgBox(summary, MsgBoxStyle.OkOnly, title & " - " & UCase(siteName))
    End Sub

    Private Sub DgClientSite_PreviewMouseRightButtonDown(sender As Object, e As MouseButtonEventArgs) Handles DgClientSite.PreviewMouseRightButtonDown
        MainWindow.SelectContextMenuRow(DgClientSite, e)
    End Sub

    Private Sub cmiCopier_Click(sender As Object, e As RoutedEventArgs)
        MainWindow.CopyContextMenuRowToClipboard(DgClientSite)
    End Sub

    Private Sub dtpDebut_SelectedDateChanged(sender As Object, e As SelectionChangedEventArgs) Handles dtpDebut.SelectedDateChanged
        ActivSaveBtn()
    End Sub
    Function DeleteSite(ByRef deletedPostCount As Integer) As Boolean
        DeleteSite = False
        deletedPostCount = 0
        If Not CanPerformOfflineDatabaseAction("DELETE", "Site") Then Return False
        If LocalModeBb Then MsgBox("Vous travaillez en MODE LOCAL ")
        Try
            Using connection As New SQLiteConnection(ResolveMainDatabaseConnectionString(iConnxStr, True))
                connection.Open()
                Using transaction As SQLiteTransaction = connection.BeginTransaction()
                    Dim siteName As String = Nothing
                    Using command As New SQLiteCommand("SELECT NomSite FROM SiteAffectation WHERE IdSite = @id", connection, transaction)
                        command.Parameters.AddWithValue("@id", RefCrt)
                        siteName = Convert.ToString(command.ExecuteScalar())
                    End Using
                    If String.IsNullOrWhiteSpace(siteName) Then
                        Throw New InvalidOperationException("Le site sélectionné est introuvable.")
                    End If

                    Using command As New SQLiteCommand(
                        "SELECT COUNT(*) FROM SiteAffectation WHERE NomSite = @name AND IdSite <> @id",
                        connection,
                        transaction)
                        command.Parameters.AddWithValue("@name", siteName)
                        command.Parameters.AddWithValue("@id", RefCrt)
                        If Convert.ToInt32(command.ExecuteScalar()) > 0 Then
                            Throw New InvalidOperationException("Plusieurs sites portent le même nom. Suppression annulée car leurs données liées ne peuvent pas être attribuées sans ambiguïté.")
                        End If
                    End Using

                    Using command As New SQLiteCommand("SELECT COUNT(*) FROM Postes WHERE NomSite = @site", connection, transaction)
                        command.Parameters.AddWithValue("@site", siteName)
                        deletedPostCount = Convert.ToInt32(command.ExecuteScalar())
                    End Using

                    Dim dependentDeletes As String() = {
                        "DELETE FROM PlanPoste WHERE Poste IN (SELECT Code FROM Postes WHERE NomSite = @site)",
                        "DELETE FROM Affectation WHERE SiteAffect = @site",
                        "DELETE FROM Events WHERE SiteEvent = @site",
                        "DELETE FROM HeureSup WHERE SiteHS = @site",
                        "DELETE FROM sortie WHERE SiteSortie = @site",
                        "DELETE FROM Postes WHERE NomSite = @site"
                    }
                    For Each deleteStatement As String In dependentDeletes
                        Using command As New SQLiteCommand(deleteStatement, connection, transaction)
                            command.Parameters.AddWithValue("@site", siteName)
                            command.ExecuteNonQuery()
                        End Using
                    Next

                    Using command As New SQLiteCommand("DELETE FROM SiteAffectation WHERE IdSite = @id", connection, transaction)
                        command.Parameters.AddWithValue("@id", RefCrt)
                        If command.ExecuteNonQuery() = 0 Then
                            Throw New InvalidOperationException("Le site sélectionné n'a pas été supprimé.")
                        End If
                    End Using

                    transaction.Commit()
                End Using
            End Using

            If Not LocalModeBb Then NotifyGeneralDatabaseChanged()
            Joper("DeleteSite at " & RefCrt, iConnxStr)
            DeleteSite = True
        Catch ex As SQLiteException
            MessageBox.Show("La suppression du site, de ses postes et de ses données liées a échoué : " & ex.Message,
                            "Suppression du site", MessageBoxButton.OK, MessageBoxImage.Error)
        Catch ex As InvalidOperationException
            MessageBox.Show(ex.Message, "Suppression du site", MessageBoxButton.OK, MessageBoxImage.Warning)
        Catch ex As ArgumentException
            MessageBox.Show("La suppression du site, de ses postes et de ses données liées a échoué : " & ex.Message,
                            "Suppression du site", MessageBoxButton.OK, MessageBoxImage.Error)
        End Try
    End Function

    Private Async Function ConfirmAndDeleteSiteAsync(siteName As String) As System.Threading.Tasks.Task
        If Not CanPerformOfflineDatabaseAction("DELETE", "Site") Then Return
        Dim actionDescription As String = "la suppression du site « " & siteName & " », de ses postes associés et de leurs données liées"
        If MessageBox.Show("Voulez-vous supprimer définitivement le site « " & siteName & " » ainsi que ses postes associés et leurs données liées (planifications, affectations, événements, heures supplémentaires et sorties) ?",
                           "SUPPRESSION", MessageBoxButton.YesNo, MessageBoxImage.Warning) <> MessageBoxResult.Yes Then Return
        If Not ConfirmAdminPassword(System.Windows.Window.GetWindow(Me), actionDescription, iConnxStr) Then Return

        Dim deletedPostCount As Integer
        If DeleteSite(deletedPostCount) Then
            Dim deletedPostsDescription As String = If(deletedPostCount = 0,
                                                       "aucun poste associé",
                                                       If(deletedPostCount = 1, "1 poste associé", deletedPostCount & " postes associés"))
            MessageBox.Show("Le site « " & siteName & " » et " & deletedPostsDescription & ", ainsi que les données liées, ont été supprimés.",
                            "Suppression du site", MessageBoxButton.OK, MessageBoxImage.Information)
            Await RefreshAfterDatabaseMutationAsync(Sub() ResetValues())
        End If
    End Function

    Private Async Sub btnDeleteAg_Click(sender As Object, e As RoutedEventArgs) Handles btnDeleteAg.Click
        Await ConfirmAndDeleteSiteAsync(TbxSite.Text)
    End Sub

    Private Async Sub cmiSuppr_Click(sender As Object, e As RoutedEventArgs) Handles cmiSuppr.Click
        Dim rowView As DataRowView = TryCast(DgClientSite.CurrentItem, DataRowView)
        If rowView IsNot Nothing AndAlso rowView.Row.ItemArray.Length > 1 Then
            RefCrt = rowView.Row.ItemArray(11).ToString
            Await ConfirmAndDeleteSiteAsync(rowView.Row.ItemArray(0).ToString)
        End If

    End Sub

    Private Sub btnExportExcel_Click(sender As Object, e As RoutedEventArgs) Handles btnExportExcel.Click
        Dim iTitre As String = "Sites "
        If dtpDebutSearch.SelectedDate.HasValue And dtpFinSearch.SelectedDate.HasValue Then
            iTitre = "Sites  du " & dtpDebutSearch.SelectedDate.Value.ToString("dd/MM/yy") & " au " & dtpFinSearch.SelectedDate.Value.ToString("dd/MM/yy")
        End If
        ExportDGtoExcel(DgClientSite, "Point_Sites", iTitre) '"Point_Entrees"

    End Sub

    Private Sub btnRefresh_Click(sender As Object, e As RoutedEventArgs) Handles btnRefresh.Click
        InialiseLoad()
    End Sub

    Private Sub btnAgrandir_Click(sender As Object, e As RoutedEventArgs) Handles btnAgrandir.Click
        btnAgrandir.Visibility = Visibility.Collapsed
        ' Se retirer du parent visuel
        Dim parent = Me.Parent
        If TypeOf parent Is ContentControl Then
            CType(parent, ContentControl).Content = Nothing
        End If
        'Dim IusercAgentsEntree As New usercAgentsEntree
        Dim iDetailW As New wdwDetails("Details des Sites", "A ce jour " & Today, Me)
        AddHandler iDetailW.Closed, Sub()
                                        retourDansMainWindow?.Invoke()
                                        btnAgrandir.Visibility = Visibility.Visible
                                    End Sub
        iDetailW.WindowStartupLocation = WindowStartupLocation.CenterOwner
        iDetailW.Topmost = True
        Dim iWtf As New WaitFrm
        iWtf.Show()
        iDetailW.Show()
        iWtf.Close()

    End Sub

    Private Sub ChbActif_Unloaded(sender As Object, e As RoutedEventArgs) Handles ChbActif.Unloaded
        If iFormLoaded Then ActivSaveBtn()
    End Sub

    Private Sub ChbActif_Changed(sender As Object, e As RoutedEventArgs) Handles ChbActif.Checked, ChbActif.Unchecked
        If iFormLoaded Then ActivSaveBtn()
    End Sub
    Sub AfficheProfilUser()
        If Not CanAddDataOrdinary Then
            btnNewData.Visibility = Visibility.Collapsed
            btnSave.Visibility = Visibility.Collapsed
            btnSaveContinue.Visibility = Visibility.Collapsed
        End If
        If Not CanModifyDataOrdinary Then
            If btnSave.Content = "Modifier et fermer" Then btnSave.Visibility = Visibility.Collapsed
            If btnSaveContinue.Content = "Modifier et Continuer" Then btnSaveContinue.Visibility = Visibility.Collapsed
            cmiModif.Visibility = Visibility.Collapsed
        End If
        If Not CanDeleteDataOrdinary And Not CanGlobalDataManage Then
            btnDeleteAg.Visibility = Visibility.Collapsed
            cmiSuppr.Visibility = Visibility.Collapsed
        End If
    End Sub

    Private Sub CltInActif_Checked(sender As Object, e As RoutedEventArgs) Handles CltInActif.Checked
        iInActif = True
        testClientActif()
    End Sub

    Private Sub CltInActif_Unchecked(sender As Object, e As RoutedEventArgs) Handles CltInActif.Unchecked
        iInActif = False
        testClientActif()
    End Sub

    Private Sub CltActif_Checked(sender As Object, e As RoutedEventArgs) Handles CltActif.Checked
        iActif = True
        testClientActif()
    End Sub

    Private Sub CltActif_Unchecked(sender As Object, e As RoutedEventArgs) Handles CltActif.Unchecked
        iActif = False
        testClientActif()
    End Sub
    Sub testClientActif()
        If iActif And iInActif Then
            AffActif = False
        Else
            AffActif = True
        End If
        If iFormLoaded Then SearchData(BtnDataSearch.Text)
    End Sub

    Private Sub btnPointScrees_Click(sender As Object, e As RoutedEventArgs) Handles btnPointScrees.Click
        Dim debut As Date = CDate("25/" & Today.AddMonths(-1).ToString("MM/yyyy"))
        Dim Fin As Date = CDate("24/" & Today.ToString("MM/yyyy"))
        'If dtpDebutSearch.SelectedDate.HasValue Then debut = dtpDebutSearch.SelectedDate
        'If dtpFinSearch.SelectedDate.HasValue Then Fin = dtpFinSearch.SelectedDate
        Dim istr As String = "SELECT s.Client, s.NomSite,date(s.DateCreation) DebutCreation ,date(s.DateFermeture) DébutFin, a.AgentAffect, c.Obs "
        istr &= " from siteaffectation s join affectation a on a.SiteAffect=s.NomSite join client c on c.NomClient=s.Client "
        istr &= " WHERE  a.DateAffect >='" & debut.ToString("yyyy-MM-dd") & "' and  a.DateAffect <='" & Fin.ToString("yyyy-MM-dd") & "'"
        istr &= " and s.DateCreation >='" & debut.ToString("yyyy-MM-dd") & "' and s.DateCreation <='" & Fin.ToString("yyyy-MM-dd") & "'"
        istr &= " and s.Actif=1 "
        'istr &= " GROUP BY s.Client, a.NomPrenoms  "
        istr &= " ORDER BY s.Client, s.NomSite"
        'ShowTempMsg(istr)
        openPointMensuel(debut, Fin, istr, "SITES CREES du " & debut.ToString("dd/MM/yyyy") & " au " & Fin.ToString("dd/MM/yyyy"), "STAGES")

    End Sub

    Private Sub btnPointSfermes_Click(sender As Object, e As RoutedEventArgs) Handles btnPointSfermes.Click
        Dim debut As Date = CDate("25/" & Today.AddMonths(-1).ToString("MM/yyyy"))
        Dim Fin As Date = CDate("24/" & Today.ToString("MM/yyyy"))
        'If dtpDebutSearch.SelectedDate.HasValue Then debut = dtpDebutSearch.SelectedDate
        'If dtpFinSearch.SelectedDate.HasValue Then Fin = dtpFinSearch.SelectedDate
        'If debut = Today Then debut =CDate( DateFinEtatFinancierMensuel &
        Dim istr As String = "SELECT s.Client, s.NomSite,date(s.DateCreation) DebutCreation ,date(s.DateFermeture) DébutFin, a.AgentAffect "
        istr &= " FROM siteaffectation s join affectation a on a.SiteAffect=s.NomSite "
        istr &= " WHERE  a.FinAffect >='" & debut.ToString("yyyy-MM-dd") & "' and  a.FinAffect <='" & Fin.ToString("yyyy-MM-dd") & "'"
        istr &= " and s.DateFermeture >='" & debut.ToString("yyyy-MM-dd") & "' and s.DateFermeture <='" & Fin.ToString("yyyy-MM-dd") & "'"
        istr &= " and s.Actif=0 "
        'istr &= " GROUP BY s.Client, a.NomPrenoms  "
        istr &= " ORDER BY s.Client, s.NomSite"
        'ShowTempMsg(istr)
        openPointMensuel(debut, Fin, istr, "SITES FERMES du " & debut.ToString("dd/MM/yyyy") & " au " & Fin.ToString("dd/MM/yyyy"), "STAGES")

    End Sub
End Class
