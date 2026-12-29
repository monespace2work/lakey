Imports System.Data
Imports System.Windows.Threading
Imports System.Windows.Media.Animation
Public Class usercNBanque
    Dim inputTimer As DispatcherTimer
    Dim iConnxStr As String
    Dim iCbxRIB As New ComboBox
    Dim iCbxNif As New ComboBox
    Dim iFormLoaded As Boolean = False
    Dim iRIB As String = ""
    Private agentData As DataTable
    Private Sub UserControl_Loaded(sender As Object, e As RoutedEventArgs)
        elpStatus.Visibility = Visibility.Visible
        DbPathGeneral = (PaphBackUp())
        iConnxStr = $"Data Source={DbPath};Version=3;"

        Initilisation()
        inputTimer = New DispatcherTimer()
        inputTimer.Interval = TimeSpan.FromSeconds(3)
        AddHandler inputTimer.Tick, AddressOf OnInputTimerElapsed
        iFormLoaded = True
        elpStatus.Visibility = Visibility.Collapsed
    End Sub
    Sub resetvalues()
        cbxAgent.SelectedIndex = -1
        cbxMatric.SelectedIndex = -1
        cbxBank.SelectedIndex = -1
        tbxFontion.Text = ""
        tbxSite.Text = ""
        tbxContact.Text = ""
        tbxNumCompt.Text = ""
        tbxNIF.Text = ""
    End Sub
    Sub Initilisation()
        Dim istr As String = " select a.NomPrenoms,a.NumMatr , a.Banque, a.NumCompte, a.NumIdFiscal NIF, a.Contacts,a.Actif from agents a "
        istr += " order by a.Actif desc, a.NomPrenoms "
        'istr += " ORDER BY crt.DebutContr desc, ag.Nomprenoms "
        agentData = LoadDataTable(istr)
        ApplyActifFilter()
        If Not FilmyCbx("select a.RefBank,a.Favorit from comptbank a where a.Actif=1 order by a.Favorit desc,a.RefBank ", cbxBank) Then cbxBank.Items.Clear()
        If Not FilmyCbx("select a.NomPrenoms from agents a order by a.Actif desc, a.NomPrenoms, a.NumMatr ", cbxAgent) Then cbxAgent.Items.Clear()
        If cbxBank.Items.Count > 0 Then cbxBank.Items.Insert(0, "")
        If Not fillRIB() Then iCbxRIB.Items.Clear()
        If Not FilmyCbx("select a.NumIdFiscal from agents a where a.NumIdFiscal not null", iCbxNif) Then iCbxNif.Items.Clear()
        tbxNIF.Text = ""
        btnValidNewData.Visibility = Visibility.Collapsed
        btnValidNewNIF.Visibility = Visibility.Collapsed
        'MsgBox(iCbxRIB.Items.Item(0))
        'select a.Banque||a.NumCompte from agents a where a.Banque not like'' and a.NumCompte not like'' order by a.Banque 
    End Sub

    Private Sub UpdateBankCounts(agentView As DataView)
        Dim withAccount As Integer = 0
        Dim withoutAccount As Integer = 0
        For Each row As DataRowView In agentView
            If row.Row.IsNull("NumCompte") Then Continue For
            If Convert.ToString(row("NumCompte")) = "" Then
                withoutAccount += 1
            Else
                withAccount += 1
            End If
        Next

        tblNbBanque.Text = "Agents affichés : " & agentView.Count &
                           " | avec un compte bancaire : " & withAccount &
                           " | sans compte bancaire : " & withoutAccount
    End Sub

    Private Sub ApplyActifFilter()
        If agentData Is Nothing Then Return

        Dim agentView As DataView = agentData.DefaultView
        agentView.RowFilter = BuildStatusRowFilter(
            "Actif",
            ckbxShowActive.IsChecked.GetValueOrDefault(),
            ckbxShowInactive.IsChecked.GetValueOrDefault())
        DgBanque.ItemsSource = agentView
        UpdateBankCounts(agentView)
    End Sub

    Private Sub DisplayStatus_CheckedChanged(sender As Object, e As RoutedEventArgs) _
        Handles ckbxShowActive.Checked, ckbxShowActive.Unchecked,
                ckbxShowInactive.Checked, ckbxShowInactive.Unchecked
        ApplyActifFilter()
    End Sub
    Private Sub OnInputTimerElapsed(sender As Object, e As EventArgs)
        inputTimer.Stop()
        Dispatcher.Invoke(Sub() SearchNumBanque(BtnAgentListeSearch.Text))
    End Sub
    Sub SearchNumBanque(KeyWord As String)
        elpStatus.Visibility = Visibility.Visible

        Dim istr As String = " select a.NomPrenoms,a.NumMatr , a.Banque, a.NumCompte, a.Contacts,a.Actif from agents a "
        If Not String.IsNullOrWhiteSpace(KeyWord) AndAlso KeyWord <> "*" AndAlso KeyWord <> "%" Then
            istr &= " where (a.NomPrenoms like '%" & KeyWord & "%' "
            istr &= " or a.Banque like '%" & KeyWord & "%' "
            istr &= " or a.NumMatr like '%" & KeyWord & "%' "
            istr &= " or a.Contacts like '%" & KeyWord & "%' "
            istr &= " or a.NumCompte like '%" & KeyWord & "%' )"
        End If
        istr += " order by a.Actif desc, a.NomPrenoms "
        agentData = LoadDataTable(istr)
        ApplyActifFilter()

        elpStatus.Visibility = Visibility.Collapsed
    End Sub

    Private Sub BtnAgentListeSearch_TextChanged(sender As Object, e As TextChangedEventArgs) Handles BtnAgentListeSearch.TextChanged
        inputTimer.Stop()
        inputTimer.Start()
    End Sub

    Private Sub BtnAgentListeSearch_KeyDown(sender As Object, e As KeyEventArgs) Handles BtnAgentListeSearch.KeyDown
        If e.Key = Key.Enter Then
            inputTimer.Stop()
            SearchNumBanque(BtnAgentListeSearch.Text)
        End If
    End Sub

    Private Sub cbxAgent_SelectionChanged(sender As Object, e As SelectionChangedEventArgs) Handles cbxAgent.SelectionChanged
        If cbxAgent.SelectedIndex >= 0 Then
            If FilmyCbx($"select a.NumMatr from agents a where a.NomPrenoms ='{Apost(cbxAgent.SelectedItem)}' order by a.NumMatr ", cbxMatric) AndAlso cbxMatric.Items.Count >= 1 Then
                cbxMatric.SelectedIndex = 0
                'tbxNIF.Text = MyStatValStr($"select a.NumIdFiscal from agents a where a.NumMatr='{cbxMatric.SelectedItem}'")

            End If
        End If
    End Sub

    Private Sub cbxMatric_SelectionChanged(sender As Object, e As SelectionChangedEventArgs) Handles cbxMatric.SelectionChanged
        If cbxMatric.SelectedIndex >= 0 Then
            Dim Istr As String = $"select a.Fonction, f.SiteAffect,a.Contacts,a.Banque,a.NumCompte,a.NumIdFiscal  from agents a join affectation f on a.NomPrenoms=f.AgentAffect where a.NumMatr ='{cbxMatric.SelectedItem}' order by f.FinAffect desc limit 1"
            Try
                Using iconxx As New Data.SQLite.SQLiteConnection("Data Source=C:\LkyRess\ManA.sqlite;Version=3;")
                    iconxx.Open()
                    Using icmdd As New Data.SQLite.SQLiteCommand(Istr, iconxx)
                        Dim iReader As Data.SQLite.SQLiteDataReader = icmdd.ExecuteReader
                        cbxBank.SelectedIndex = -1
                        tbxNumCompt.Text = ""
                        tbxNIF.Text = ""
                        'iFormLoaded = False
                        While iReader.Read
                            If Not IsDBNull(iReader(0)) Then tbxFontion.Text = iReader(0)
                            If Not IsDBNull(iReader(1)) Then tbxSite.Text = iReader(1)
                            If Not IsDBNull(iReader(2)) Then tbxContact.Text = iReader(2)
                            If Not IsDBNull(iReader(3)) Then cbxBank.SelectedItem = iReader(3)
                            If Not IsDBNull(iReader(4)) Then tbxNumCompt.Text = iReader(4)
                            If Not IsDBNull(iReader(5)) Then tbxNIF.Text = iReader(5)
                        End While
                    End Using
                End Using

            Catch ex As Exception
                MsgBox(ex.Message)
            End Try
            iFormLoaded = True
            'ActivValidBtn()
        End If
    End Sub
    Function fillRIB() As Boolean
        fillRIB = False
        Dim Istr As String = $"select a.Banque||a.NumCompte from agents a where a.Banque not like'' and a.NumCompte not like'' order by a.Banque"
        Try
            Using iconxx As New Data.SQLite.SQLiteConnection("Data Source=C:\LkyRess\ManA.sqlite;Version=3;")
                iconxx.Open()
                Using icmdd As New Data.SQLite.SQLiteCommand(Istr, iconxx)
                    Dim iReader As Data.SQLite.SQLiteDataReader = icmdd.ExecuteReader
                    iCbxRIB.Items.Clear()

                    While iReader.Read
                        If Not IsDBNull(iReader(0)) Then iCbxRIB.Items.Add(EffaceToutEspace(iReader(0)))
                    End While
                    If iCbxRIB.Items.Count >= 1 Then fillRIB = True
                End Using
            End Using

        Catch ex As Exception
            MsgBox(ex.Message)
        End Try

    End Function

    Private Sub cbxBank_SelectionChanged(sender As Object, e As SelectionChangedEventArgs) Handles cbxBank.SelectionChanged
        If iFormLoaded Then
            If cbxBank.SelectedIndex <= 0 Then
                tbxNumCompt.Text = ""
                tbxNumCompt.IsEnabled = False
            Else
                tbxNumCompt.IsEnabled = True
            End If
            MyRIB()
        End If
        ActivValidBtn()
    End Sub

    Private Sub DgBanque_MouseDoubleClick(sender As Object, e As MouseButtonEventArgs) Handles DgBanque.MouseDoubleClick
        Dim rowView As Data.DataRowView = TryCast(DgBanque.CurrentItem, Data.DataRowView)
        expEditor.IsExpanded = True
        LoadRowItems(rowView)
    End Sub
    Sub LoadRowItems(rowView As Data.DataRowView)
        If rowView IsNot Nothing AndAlso rowView.Row.ItemArray.Length > 1 Then
            If Not IsNothing(rowView.Row.ItemArray(0).ToString) Then
                cbxAgent.SelectedItem = rowView.Row.ItemArray(0).ToString
                cbxMatric.SelectedItem = rowView.Row.ItemArray(1).ToString
                tbxNIF.Text = rowView.Row.ItemArray(4).ToString
                'tbxSite.Text = rowView.Row.ItemArray(3).ToString
                'tbxContact.Text = rowView.Row.ItemArray(4).ToString
                'cbxBank.SelectedItem = rowView.Row.ItemArray(5).ToString
                'tbxNumCompt.Text = rowView.Row.ItemArray(6).ToString
                'CasValidation = 1
                btnValidNewData.Content = "MODIFIER"
                btnValidNewNIF.Content = "MODIFIER"
            Else
                'CasValidation = 0
                btnValidNewData.Content = "AJOUTER"
                btnValidNewNIF.Content = "AJOUTER"
            End If
        End If

        'MsgBox(iRIB)

        ActivValidBtn()
        'AfficheProfilUser()

    End Sub
    Sub MyRIB()
        If iFormLoaded Then iRIB = EffaceToutEspace(cbxBank.Text & tbxNumCompt.Text)
        'MsgBox(iRIB)
    End Sub
    Sub ActivValidBtn()
        MyRIB()
        If cbxBank.SelectedIndex >= 0 AndAlso cbxMatric.SelectedIndex >= 0 AndAlso iCbxRIB.Items.Count > 0 Then
            btnValidNewData.Visibility = Visibility.Visible
            If cbxBank.SelectedIndex > 0 And tbxNumCompt.Text.Trim.Length <= 2 Then btnValidNewData.Visibility = Visibility.Collapsed
        Else
            btnValidNewData.Visibility = Visibility.Collapsed
        End If
        AfficheProfilUser()
    End Sub

    Private Sub tbxNumCompt_TextChanged(sender As Object, e As TextChangedEventArgs) Handles tbxNumCompt.TextChanged
        ActivValidBtn()
    End Sub

    Private Sub btnValidNewData_Click(sender As Object, e As RoutedEventArgs) Handles btnValidNewData.Click
        If MessageBox.Show("Modifier ce compte ?", "MODIFICATION...", MessageBoxButton.YesNo, MessageBoxImage.Question) = MessageBoxResult.Yes Then
            Dim iStr As String = ""
            iStr = "update agents  set "
            iStr &= $"Banque='{Apost(cbxBank.SelectedItem)}', NumCompte='{ Apost(tbxNumCompt.Text)}', OpTime='{Now.ToString("yyyy-MM-dd HH:mm:ss")}' where NumMatr='{Apost(cbxMatric.SelectedItem)}'"
            If SaveNewData(iStr, iConnxStr) Then
                Joper("Modif new Agent Compte de " & cbxAgent.SelectedItem, iConnxStr)
                MsgBox("MODIFICATION réalisée avec succès")
                Initilisation()
                resetvalues()
            Else
                ShowTempMsg("Echec d'enregistrement " & iStr)
            End If
        End If

    End Sub

    Private Sub btnCancel_Click(sender As Object, e As RoutedEventArgs) Handles btnCancel.Click
        resetvalues()
    End Sub
    Sub AfficheProfilUser()
        If Not CanAddDataSpecial Then
            btnValidNewData.Visibility = Visibility.Collapsed
        End If
        If Not CanModifyDataSpecial Then
            btnValidNewData.Visibility = Visibility.Collapsed
        End If
    End Sub

    Private Sub btnValidNewNIF_Click(sender As Object, e As RoutedEventArgs) Handles btnValidNewNIF.Click
        If MessageBox.Show("Modifier ce NIF ?", "MODIFICATION...", MessageBoxButton.YesNo, MessageBoxImage.Question) = MessageBoxResult.Yes Then
            Dim iStr As String = ""
            iStr = "update agents  set "
            iStr &= $"NumIdFiscal='{Apost(tbxNIF.Text)}', OpTime='{Now.ToString("yyyy-MM-dd HH:mm:ss")}' where NumMatr='{Apost(cbxMatric.SelectedItem)}'"
            If SaveNewData(iStr, iConnxStr) Then
                Joper("Modif new Agent NIF de " & cbxAgent.SelectedItem, iConnxStr)
                MsgBox("MODIFICATION réalisée avec succès")
                Initilisation()
                resetvalues()
            Else
                ShowTempMsg("Echec d'enregistrement " & iStr)
            End If
        End If

    End Sub

    Private Sub tbxNIF_TextChanged(sender As Object, e As TextChangedEventArgs) Handles tbxNIF.TextChanged
        If tbxNIF.Text.Trim.Length >= 10 And Not iCbxNif.Items.Contains(tbxNIF.Text.Trim) And cbxAgent.SelectedIndex >= 0 Then
            btnValidNewNIF.Visibility = Visibility.Visible
        Else
            btnValidNewNIF.Visibility = Visibility.Collapsed
        End If
    End Sub

    Private Sub btnCancelNif_Click(sender As Object, e As RoutedEventArgs) Handles btnCancelNif.Click
        If cbxMatric.SelectedIndex < 0 Then
            tbxNIF.Text = ""
        Else
            tbxNIF.Text = MyStatValStr($"select a.NumIdFiscal from agents a where a.NumMatr='{cbxMatric.SelectedItem}'")
        End If
    End Sub

    Private Async Sub btnExportExcel_Click(sender As Object, e As RoutedEventArgs) Handles btnExportExcel.Click
        StartExportProgress()
        Try
            Await Task.Delay(100)
            ExportDGtoExcel(DgBanque, "Informations_bancaires", "Informations bancaires des agents")
        Finally
            StopExportProgress()
        End Try
    End Sub

    Private Sub StartExportProgress()
        btnExportExcel.IsEnabled = False
        stpExportProgress.Visibility = Visibility.Visible
        Dim storyboard = TryCast(Resources("ExportProgressStoryboard"), Storyboard)
        storyboard?.Begin(stpExportProgress, True)
    End Sub

    Private Sub StopExportProgress()
        Dim storyboard = TryCast(Resources("ExportProgressStoryboard"), Storyboard)
        storyboard?.Stop(stpExportProgress)
        stpExportProgress.Visibility = Visibility.Collapsed
        btnExportExcel.IsEnabled = True
    End Sub
End Class
