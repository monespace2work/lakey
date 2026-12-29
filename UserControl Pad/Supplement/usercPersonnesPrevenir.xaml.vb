Imports System.Data
Imports System.Data.SQLite
Imports System.Collections.Generic
Imports System.Linq
Imports System.Windows.Media.Animation

Public Class usercPersonnesPrevenir
    Private Const AgentFields As String =
        "Contacts, Quartier, VilleResidence, PersPrevNom, PersPrevContact, PersPrevRelation, PersPrevNom2, PersPrevContact2, PersPrevRelation2"
    Private Shared ReadOnly ResidenceFields As String() = {"Contacts", "Quartier", "VilleResidence"}
    Private Shared ReadOnly FirstPersonFields As String() = {"PersPrevNom", "PersPrevContact", "PersPrevRelation"}
    Private Shared ReadOnly SecondPersonFields As String() = {"PersPrevNom2", "PersPrevContact2", "PersPrevRelation2"}
    Private Shared ReadOnly SearchFields As String() = {
        "NumMatr", "NomPrenoms", "Contacts", "Quartier", "VilleResidence",
        "PersPrevNom", "PersPrevContact", "PersPrevRelation",
        "PersPrevNom2", "PersPrevContact2", "PersPrevRelation2"
    }
    Private ReadOnly updateFields As String() = {
        "Contacts", "Quartier", "VilleResidence", "PersPrevNom", "PersPrevContact", "PersPrevRelation",
        "PersPrevNom2", "PersPrevContact2", "PersPrevRelation2"
    }
    Private connectionString As String
    Private selectedMatricule As String
    Private agentData As DataTable
    Private persistedValues As New Dictionary(Of String, String)(StringComparer.Ordinal)
    Private loadingAgentValues As Boolean

    Private Sub UserControl_Loaded(sender As Object, e As RoutedEventArgs)
        DbPathGeneral = PaphBackUp()
        connectionString = $"Data Source={DbPath};Version=3;"
        LoadAgents()
        btnImportCsv.IsEnabled = CanModifyDataSpecial
        SetEditorExpanded(False)
        UpdateValidationState()
    End Sub

    Private Sub LoadAgents()
        Dim query As String =
            "SELECT NumMatr, NomPrenoms, Actif, Contacts, Quartier, VilleResidence, PersPrevNom, PersPrevContact, " &
            "PersPrevRelation, PersPrevNom2, PersPrevContact2, PersPrevRelation2 " &
            "FROM agents ORDER BY Actif DESC, NomPrenoms"
        agentData = LoadDataTable(query, connectionString)
        DgPersonnes.ItemsSource = agentData.DefaultView
        ApplyAgentFilters()
    End Sub

    Private Sub ApplyAgentFilters()
        If agentData Is Nothing Then Return

        Dim statusFilter As String = BuildStatusRowFilter(
            "Actif",
            ckbxShowActive.IsChecked.GetValueOrDefault(),
            ckbxShowInactive.IsChecked.GetValueOrDefault())
        Dim searchFilter As String = ""
        Dim keyword As String = tbxRecherche.Text.Trim()
        If keyword.Length > 0 Then
            Dim escapedKeyword As String = EscapeRowFilterValue(keyword)
            searchFilter = "(" & String.Join(
                " OR ",
                SearchFields.Select(Function(field) "[" & field & "] LIKE '%" & escapedKeyword & "%'")) & ")"
        End If

        If statusFilter.Length = 0 Then
            agentData.DefaultView.RowFilter = searchFilter
        ElseIf searchFilter.Length = 0 Then
            agentData.DefaultView.RowFilter = statusFilter
        Else
            agentData.DefaultView.RowFilter = "(" & statusFilter & ") AND " & searchFilter
        End If
    End Sub

    Private Shared Function EscapeRowFilterValue(value As String) As String
        Return value.Replace("[", "[[]").
                     Replace("%", "[%]").
                     Replace("*", "[*]").
                     Replace("'", "''")
    End Function

    Private Sub AgentFilters_Changed(sender As Object, e As RoutedEventArgs) _
        Handles ckbxShowActive.Checked, ckbxShowActive.Unchecked,
                ckbxShowInactive.Checked, ckbxShowInactive.Unchecked
        ApplyAgentFilters()
    End Sub

    Private Sub tbxRecherche_TextChanged(sender As Object, e As TextChangedEventArgs) Handles tbxRecherche.TextChanged
        ApplyAgentFilters()
    End Sub

    Private Sub DgPersonnes_SelectionChanged(sender As Object, e As SelectionChangedEventArgs)
        Dim rowView As DataRowView = TryCast(DgPersonnes.SelectedItem, DataRowView)
        If rowView Is Nothing Then
            ClearEditor()
            Return
        End If

        loadingAgentValues = True
        selectedMatricule = Convert.ToString(rowView("NumMatr"))
        tblAgentSelectionne.Text = Convert.ToString(rowView("NomPrenoms")) & " — " & selectedMatricule
        tbxContacts.Text = FieldValue(rowView, "Contacts")
        tbxQuartier.Text = FieldValue(rowView, "Quartier")
        tbxVilleResidence.Text = FieldValue(rowView, "VilleResidence")
        tbxPersPrevNom.Text = FieldValue(rowView, "PersPrevNom")
        tbxPersPrevContact.Text = FieldValue(rowView, "PersPrevContact")
        tbxPersPrevRelation.Text = FieldValue(rowView, "PersPrevRelation")
        tbxPersPrevNom2.Text = FieldValue(rowView, "PersPrevNom2")
        tbxPersPrevContact2.Text = FieldValue(rowView, "PersPrevContact2")
        tbxPersPrevRelation2.Text = FieldValue(rowView, "PersPrevRelation2")
        persistedValues = EditorValues()
        loadingAgentValues = False
        UpdateValidationState()
    End Sub

    Private Sub DgPersonnes_MouseDoubleClick(sender As Object, e As MouseButtonEventArgs)
        If DgPersonnes.SelectedItem IsNot Nothing Then
            SetEditorExpanded(True)
        End If
    End Sub

    Private Sub btnToggleEditor_Click(sender As Object, e As RoutedEventArgs)
        SetEditorExpanded(bdrResidence.Visibility <> Visibility.Visible)
    End Sub

    Private Sub SetEditorExpanded(expanded As Boolean)
        bdrResidence.Visibility = If(expanded, Visibility.Visible, Visibility.Collapsed)
        bdrPersons.Visibility = If(expanded, Visibility.Visible, Visibility.Collapsed)
        dplEditorActions.Visibility = If(expanded, Visibility.Visible, Visibility.Collapsed)
        btnToggleEditor.Content = If(expanded, "PLIER LA ZONE", "AFFICHER LA ZONE")
    End Sub

    Private Shared Function FieldValue(row As DataRowView, fieldName As String) As String
        Return If(row.Row.IsNull(fieldName), "", Convert.ToString(row(fieldName)))
    End Function

    Private Function EditorValues() As Dictionary(Of String, String)
        Return New Dictionary(Of String, String)(StringComparer.Ordinal) From {
            {"Contacts", tbxContacts.Text.Trim()},
            {"Quartier", tbxQuartier.Text.Trim()},
            {"VilleResidence", tbxVilleResidence.Text.Trim()},
            {"PersPrevNom", tbxPersPrevNom.Text.Trim()},
            {"PersPrevContact", tbxPersPrevContact.Text.Trim()},
            {"PersPrevRelation", tbxPersPrevRelation.Text.Trim()},
            {"PersPrevNom2", tbxPersPrevNom2.Text.Trim()},
            {"PersPrevContact2", tbxPersPrevContact2.Text.Trim()},
            {"PersPrevRelation2", tbxPersPrevRelation2.Text.Trim()}
        }
    End Function

    Private Shared Function ValidateGroups(values As IDictionary(Of String, String), context As String) As String
        If Not IsResidenceValid(values) Then
            Return context & " : les contacts, le quartier et la ville de résidence sont obligatoires."
        End If
        If Not GroupHasAll(values, "Quartier", "VilleResidence") Then
            Return context & " : le quartier et la ville de résidence sont obligatoires."
        End If
        If Not String.IsNullOrWhiteSpace(values("Contacts")) AndAlso
           (Not HasAtLeastTwoCharacters(values("Contacts")) OrElse Not HasValidPhone(values("Contacts"))) Then
            Return context & " : le contact de l'agent doit contenir au moins huit chiffres."
        End If
        If Not GroupIsComplete(values, "PersPrevNom", "PersPrevContact", "PersPrevRelation") Then
            Return context & " : le nom, le contact et la relation de la première personne doivent être renseignés ensemble."
        End If
        If FirstPersonFields.Any(Function(field) Not String.IsNullOrWhiteSpace(values(field))) AndAlso
           Not IsFirstPersonValid(values) Then
            Return context & " : la première personne doit avoir des champs d'au moins deux caractères et un contact contenant au moins huit chiffres."
        End If
        If Not GroupIsComplete(values, "PersPrevNom2", "PersPrevContact2", "PersPrevRelation2") Then
            Return context & " : le nom, le contact et la relation de la deuxième personne doivent être renseignés ensemble."
        End If
        If SecondPersonFields.Any(Function(field) Not String.IsNullOrWhiteSpace(values(field))) Then
            If Not IsFirstPersonValid(values) Then
                Return context & " : la première personne doit être valide avant de renseigner la deuxième."
            End If
            If Not IsSecondPersonValid(values) Then
                Return context & " : la deuxième personne doit avoir des champs d'au moins deux caractères et un contact contenant au moins huit chiffres."
            End If
        End If
        Return Nothing
    End Function

    Private Shared Function GroupIsComplete(values As IDictionary(Of String, String), ParamArray fields As String()) As Boolean
        Dim filledCount As Integer = fields.Count(Function(field) Not String.IsNullOrWhiteSpace(values(field)))
        Return filledCount = 0 OrElse filledCount = fields.Length
    End Function

    Private Shared Function GroupHasAll(values As IDictionary(Of String, String), ParamArray fields As String()) As Boolean
        Return fields.All(Function(field) HasAtLeastTwoCharacters(values(field)))
    End Function

    Private Shared Function HasAtLeastTwoCharacters(value As String) As Boolean
        Return If(value, "").Trim().Length >= 2
    End Function

    Private Shared Function HasValidPhone(value As String) As Boolean
        Return If(value, "").Count(Function(character) Char.IsDigit(character)) >= 8
    End Function

    Private Shared Function IsResidenceValid(values As IDictionary(Of String, String)) As Boolean
        Return HasAtLeastTwoCharacters(values("Contacts")) AndAlso
               HasValidPhone(values("Contacts")) AndAlso
               HasAtLeastTwoCharacters(values("Quartier")) AndAlso
               HasAtLeastTwoCharacters(values("VilleResidence"))
    End Function

    Private Shared Function IsFirstPersonValid(values As IDictionary(Of String, String)) As Boolean
        Return FirstPersonFields.All(Function(field) HasAtLeastTwoCharacters(values(field))) AndAlso
               HasValidPhone(values("PersPrevContact"))
    End Function

    Private Shared Function IsSecondPersonValid(values As IDictionary(Of String, String)) As Boolean
        Return SecondPersonFields.All(Function(field) HasAtLeastTwoCharacters(values(field))) AndAlso
               HasValidPhone(values("PersPrevContact2"))
    End Function

    Private Function IsGroupPersisted(values As IDictionary(Of String, String), fields As IEnumerable(Of String)) As Boolean
        Return fields.All(
            Function(field) persistedValues.ContainsKey(field) AndAlso
                            String.Equals(values(field), persistedValues(field), StringComparison.Ordinal))
    End Function

    Private Sub UpdateValidationState()
        If loadingAgentValues Then Return

        Dim values As Dictionary(Of String, String) = EditorValues()
        Dim canModify As Boolean = Not String.IsNullOrWhiteSpace(selectedMatricule) AndAlso CanModifyDataSpecial
        Dim residenceReady As Boolean = canModify AndAlso IsResidenceValid(values) AndAlso IsGroupPersisted(values, ResidenceFields)
        Dim firstPersonReady As Boolean = residenceReady AndAlso IsFirstPersonValid(values) AndAlso IsGroupPersisted(values, FirstPersonFields)

        stpResidence.IsEnabled = canModify
        stpPersAperv1.IsEnabled = residenceReady
        stpPersAperv2.IsEnabled = firstPersonReady
        bdrResidence.Opacity = If(canModify, 1.0, 0.72)
        stpPersAperv1.Opacity = If(residenceReady, 1.0, 0.72)
        stpPersAperv2.Opacity = If(firstPersonReady, 1.0, 0.72)

        SetValidationButton(btnValidResidence, canModify AndAlso IsResidenceValid(values))
        SetValidationButton(btnValidPers1, residenceReady AndAlso IsFirstPersonValid(values))
        SetValidationButton(btnValidPers2, firstPersonReady AndAlso IsSecondPersonValid(values))
        SetValidationButton(btnViderResidence, canModify)
        SetValidationButton(btnViderPers1, residenceReady)
        SetValidationButton(btnViderPers2, firstPersonReady)
    End Sub

    Private Shared Sub SetValidationButton(button As Button, isValid As Boolean)
        button.Visibility = If(isValid, Visibility.Visible, Visibility.Collapsed)
        button.IsEnabled = isValid
    End Sub

    Private Sub AgentFields_TextChanged(sender As Object, e As TextChangedEventArgs)
        UpdateValidationState()
    End Sub

    Private Sub btnViderResidence_Click(sender As Object, e As RoutedEventArgs)
        If Not btnViderResidence.IsEnabled Then Return
        Dim updates As New Dictionary(Of String, String)(StringComparer.Ordinal) From {
            {"Contacts", ""},
            {"Quartier", ""},
            {"VilleResidence", ""}
        }
        SaveStage(updates, "Effacer définitivement le quartier et la ville de résidence ?",
                  "Effacement du quartier et de la ville de résidence de ")
    End Sub

    Private Sub btnViderPers1_Click(sender As Object, e As RoutedEventArgs)
        If Not btnViderPers1.IsEnabled Then Return
        Dim updates As New Dictionary(Of String, String)(StringComparer.Ordinal) From {
            {"PersPrevNom", ""},
            {"PersPrevContact", ""},
            {"PersPrevRelation", ""},
            {"PersPrevNom2", ""},
            {"PersPrevContact2", ""},
            {"PersPrevRelation2", ""}
        }
        SaveStage(updates,
                  "Effacer définitivement les deux personnes à prévenir ? La deuxième dépend de la première.",
                  "Effacement des deux personnes à prévenir de ")
    End Sub

    Private Sub btnViderPers2_Click(sender As Object, e As RoutedEventArgs)
        If Not btnViderPers2.IsEnabled Then Return
        Dim updates As New Dictionary(Of String, String)(StringComparer.Ordinal) From {
            {"PersPrevNom2", ""},
            {"PersPrevContact2", ""},
            {"PersPrevRelation2", ""}
        }
        SaveStage(updates, "Effacer définitivement la deuxième personne à prévenir ?",
                  "Effacement de la deuxième personne à prévenir de ")
    End Sub

    Private Sub btnImportCsv_Click(sender As Object, e As RoutedEventArgs) Handles btnImportCsv.Click
        If Not CanModifyDataSpecial Then
            MessageBox.Show("Vous n'avez pas les droits nécessaires pour importer ces informations.", "Accès refusé", MessageBoxButton.OK, MessageBoxImage.Warning)
            Return
        End If
        Dim dialog As New Microsoft.Win32.OpenFileDialog With {
            .Title = "Importer les personnes à prévenir depuis un fichier CSV",
            .Filter = "Fichiers CSV (*.csv)|*.csv|Tous les fichiers (*.*)|*.*",
            .CheckFileExists = True,
            .Multiselect = False
        }
        If dialog.ShowDialog() <> True Then Return

        Try
            Dim table As DataTable = ReadCsvTable(dialog.FileName)
            If Not CsvHasColumn(table, "NumMatr", "Matricule") Then
                Throw New FormatException("Le CSV doit contenir une colonne NumMatr ou Matricule.")
            End If
            Dim columnsByField As New Dictionary(Of String, String()) From {
                {"Contacts", New String() {"Contacts", "Contact"}},
                {"Quartier", New String() {"Quartier"}},
                {"VilleResidence", New String() {"VilleResidence", "Ville de résidence", "Ville"}},
                {"PersPrevNom", New String() {"PersPrevNom"}},
                {"PersPrevContact", New String() {"PersPrevContact"}},
                {"PersPrevRelation", New String() {"PersPrevRelation"}},
                {"PersPrevNom2", New String() {"PersPrevNom2"}},
                {"PersPrevContact2", New String() {"PersPrevContact2"}},
                {"PersPrevRelation2", New String() {"PersPrevRelation2"}}
            }
            Dim includedFields As String() = updateFields.Where(
                Function(field) CsvHasColumn(table, columnsByField(field))).ToArray()
            If includedFields.Length = 0 Then
                Throw New FormatException("Le CSV doit contenir au moins une colonne d'information à mettre à jour.")
            End If
            If table.Rows.Count = 0 Then
                MessageBox.Show("Le fichier CSV ne contient aucune donnée à importer.", "Import CSV", MessageBoxButton.OK, MessageBoxImage.Information)
                Return
            End If
            If MessageBox.Show(
                "Importer les informations de " & table.Rows.Count & " agent(s) ? Les cellules vides resteront inchangées. " &
                "Toute l'opération sera annulée si une ligne est invalide.",
                "Confirmation de l'import CSV", MessageBoxButton.YesNo, MessageBoxImage.Question) <> MessageBoxResult.Yes Then Return

            ImportCsv(table, columnsByField, includedFields, dialog.FileName)
            If Not LocalModeBb Then NotifyGeneralDatabaseChanged()
            LoadAgents()
            MessageBox.Show(table.Rows.Count & " ligne(s) importée(s) avec succès.", "Import CSV", MessageBoxButton.OK, MessageBoxImage.Information)
        Catch ex As Exception
            MessageBox.Show("L'import CSV a échoué : " & ex.Message, "Import CSV", MessageBoxButton.OK, MessageBoxImage.Error)
        End Try
    End Sub

    Private Sub ImportCsv(table As DataTable, columnsByField As IDictionary(Of String, String()),
                          includedFields As IEnumerable(Of String), filePath As String)
        Using connection As New SQLiteConnection(ResolveMainDatabaseConnectionString(connectionString, True))
            connection.Open()
            Using transaction As SQLiteTransaction = connection.BeginTransaction()
                Dim seenMatricules As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
                For index As Integer = 0 To table.Rows.Count - 1
                    Dim row As DataRow = table.Rows(index)
                    Dim rowNumber As Integer = index + 2
                    Dim matricule As String = CsvValue(row, "NumMatr", "Matricule")
                    If String.IsNullOrWhiteSpace(matricule) Then
                        Throw New FormatException("Ligne " & rowNumber & " : le matricule est obligatoire.")
                    End If
                    If Not seenMatricules.Add(matricule) Then
                        Throw New FormatException("Ligne " & rowNumber & " : le matricule « " & matricule & " » apparaît plusieurs fois.")
                    End If

                    Dim originalValues As Dictionary(Of String, String) = ReadCurrentValues(connection, transaction, matricule, rowNumber)
                    Dim values As New Dictionary(Of String, String)(originalValues, StringComparer.Ordinal)
                    Dim updates As New Dictionary(Of String, String)(StringComparer.Ordinal)
                    For Each field As String In includedFields
                        Dim importedValue As String = CsvValue(row, columnsByField(field))
                        If importedValue.Length = 0 Then Continue For
                        values(field) = importedValue
                        updates(field) = importedValue
                    Next
                    If updates.Count = 0 Then
                        Throw New FormatException("Ligne " & rowNumber & " : aucune valeur à mettre à jour.")
                    End If
                    If updates.Keys.Any(Function(field) FirstPersonFields.Contains(field)) AndAlso
                       Not IsResidenceValid(originalValues) Then
                        Throw New FormatException("Ligne " & rowNumber & " : le quartier et la ville doivent être valides et déjà enregistrés avant la première personne.")
                    End If
                    If updates.Keys.Any(Function(field) SecondPersonFields.Contains(field)) AndAlso
                       Not IsFirstPersonValid(originalValues) Then
                        Throw New FormatException("Ligne " & rowNumber & " : la première personne doit être valide et déjà enregistrée avant la deuxième.")
                    End If
                    Dim validationError As String = ValidateGroups(values, "Ligne " & rowNumber)
                    If validationError IsNot Nothing Then Throw New FormatException(validationError)

                    UpdateSelectedFields(connection, transaction, matricule, updates)
                Next

                JoperInTransaction(connection, transaction,
                                   "Import CSV personnes à prévenir : " & table.Rows.Count & " ligne(s)",
                                   "IMPORT", "Agents", IO.Path.GetFileName(filePath), IO.Path.GetFullPath(filePath))
                transaction.Commit()
            End Using
        End Using
    End Sub

    Private Shared Function ReadCurrentValues(connection As SQLiteConnection, transaction As SQLiteTransaction,
                                              matricule As String, rowNumber As Integer) As Dictionary(Of String, String)
        Dim result As New Dictionary(Of String, String)(StringComparer.Ordinal)
        Using command As New SQLiteCommand(
            "SELECT " & AgentFields & " FROM agents WHERE NumMatr=@NumMatr",
            connection, transaction)
            command.Parameters.AddWithValue("@NumMatr", matricule)
            Using reader As SQLiteDataReader = command.ExecuteReader()
                If Not reader.Read() Then
                    Throw New InvalidOperationException("Ligne " & rowNumber & " : agent introuvable pour le matricule « " & matricule & " ».")
                End If
                For Each field As String In {"Contacts", "Quartier", "VilleResidence", "PersPrevNom", "PersPrevContact", "PersPrevRelation", "PersPrevNom2", "PersPrevContact2", "PersPrevRelation2"}
                    result(field) = If(reader.IsDBNull(reader.GetOrdinal(field)), "", Convert.ToString(reader(field)))
                Next
                If reader.Read() Then
                    Throw New InvalidOperationException("Ligne " & rowNumber & " : le matricule « " & matricule & " » n'est pas unique.")
                End If
            End Using
        End Using
        Return result
    End Function

    Private Shared Sub UpdateSelectedFields(connection As SQLiteConnection, transaction As SQLiteTransaction,
                                            matricule As String, values As IDictionary(Of String, String))
        Dim setClause As String = String.Join(", ", values.Keys.Select(Function(field) field & "=@" & field))
        Using command As New SQLiteCommand(
            "UPDATE agents SET " & setClause & ", OpTime=@OpTime WHERE NumMatr=@NumMatr",
            connection, transaction)
            For Each item As KeyValuePair(Of String, String) In values
                If String.IsNullOrEmpty(item.Value) Then
                    command.Parameters.AddWithValue("@" & item.Key, DBNull.Value)
                Else
                    command.Parameters.AddWithValue("@" & item.Key, item.Value)
                End If
            Next
            command.Parameters.AddWithValue("@OpTime", Now.ToString("yyyy-MM-dd HH:mm:ss"))
            command.Parameters.AddWithValue("@NumMatr", matricule)
            If command.ExecuteNonQuery() <> 1 Then
                Throw New InvalidOperationException("L'agent du matricule « " & matricule & " » n'a pas pu être mis à jour.")
            End If
        End Using
    End Sub

    Private Sub btnAnnuler_Click(sender As Object, e As RoutedEventArgs)
        Dim rowView As DataRowView = TryCast(DgPersonnes.SelectedItem, DataRowView)
        If rowView Is Nothing Then
            ClearEditor()
        Else
            DgPersonnes_SelectionChanged(DgPersonnes, Nothing)
        End If
    End Sub

    Private Sub ClearEditor()
        loadingAgentValues = True
        selectedMatricule = Nothing
        tblAgentSelectionne.Text = "Sélectionnez un agent dans la liste."
        tbxContacts.Clear()
        tbxQuartier.Clear()
        tbxVilleResidence.Clear()
        tbxPersPrevNom.Clear()
        tbxPersPrevContact.Clear()
        tbxPersPrevRelation.Clear()
        tbxPersPrevNom2.Clear()
        tbxPersPrevContact2.Clear()
        tbxPersPrevRelation2.Clear()
        persistedValues.Clear()
        loadingAgentValues = False
        UpdateValidationState()
    End Sub

    Private Sub btnValidResidence_Click(sender As Object, e As RoutedEventArgs) Handles btnValidResidence.Click
        If Not btnValidResidence.IsEnabled Then Return
        Dim updates As New Dictionary(Of String, String)(StringComparer.Ordinal) From {
            {"Contacts", tbxContacts.Text.Trim()},
            {"Quartier", tbxQuartier.Text.Trim()},
            {"VilleResidence", tbxVilleResidence.Text.Trim()}
        }
        SaveStage(updates, "Modifier le quartier et la ville de résidence ?",
                  "Mise à jour du quartier et de la ville de résidence de ")
    End Sub

    Private Sub btnValidPers1_Click(sender As Object, e As RoutedEventArgs) Handles btnValidPers1.Click
        If Not btnValidPers1.IsEnabled Then Return
        Dim updates As New Dictionary(Of String, String)(StringComparer.Ordinal) From {
            {"PersPrevNom", tbxPersPrevNom.Text.Trim()},
            {"PersPrevContact", tbxPersPrevContact.Text.Trim()},
            {"PersPrevRelation", tbxPersPrevRelation.Text.Trim()}
        }
        SaveStage(updates, "Modifier la première personne à prévenir ?",
                  "Mise à jour de la première personne à prévenir de ")
    End Sub

    Private Sub btnValidPers2_Click(sender As Object, e As RoutedEventArgs) Handles btnValidPers2.Click
        If Not btnValidPers2.IsEnabled Then Return
        Dim updates As New Dictionary(Of String, String)(StringComparer.Ordinal) From {
            {"PersPrevNom2", tbxPersPrevNom2.Text.Trim()},
            {"PersPrevContact2", tbxPersPrevContact2.Text.Trim()},
            {"PersPrevRelation2", tbxPersPrevRelation2.Text.Trim()}
        }
        SaveStage(updates, "Modifier la deuxième personne à prévenir ?",
                  "Mise à jour de la deuxième personne à prévenir de ")
    End Sub

    Private Sub SaveStage(updates As IDictionary(Of String, String), confirmation As String, operation As String)
        If String.IsNullOrWhiteSpace(selectedMatricule) OrElse Not CanModifyDataSpecial Then Return
        If MessageBox.Show(confirmation, "Confirmation", MessageBoxButton.YesNo, MessageBoxImage.Question) <> MessageBoxResult.Yes Then Return

        Dim matricule As String = selectedMatricule
        Try
            Using connection As New SQLiteConnection(ResolveMainDatabaseConnectionString(connectionString, True))
                connection.Open()
                Using transaction As SQLiteTransaction = connection.BeginTransaction()
                    UpdateSelectedFields(connection, transaction, matricule, updates)
                    JoperInTransaction(connection, transaction,
                                       operation & matricule,
                                       "UPDATE", "Agents", matricule)
                    transaction.Commit()
                End Using
            End Using
            If Not LocalModeBb Then NotifyGeneralDatabaseChanged()

            loadingAgentValues = True
            For Each item As KeyValuePair(Of String, String) In updates
                persistedValues(item.Key) = item.Value
                Select Case item.Key
                    Case "Contacts"
                        tbxContacts.Text = item.Value
                    Case "Quartier"
                        tbxQuartier.Text = item.Value
                    Case "VilleResidence"
                        tbxVilleResidence.Text = item.Value
                    Case "PersPrevNom"
                        tbxPersPrevNom.Text = item.Value
                    Case "PersPrevContact"
                        tbxPersPrevContact.Text = item.Value
                    Case "PersPrevRelation"
                        tbxPersPrevRelation.Text = item.Value
                    Case "PersPrevNom2"
                        tbxPersPrevNom2.Text = item.Value
                    Case "PersPrevContact2"
                        tbxPersPrevContact2.Text = item.Value
                    Case "PersPrevRelation2"
                        tbxPersPrevRelation2.Text = item.Value
                End Select
            Next
            loadingAgentValues = False
            Dim selectedRow As DataRowView = TryCast(DgPersonnes.SelectedItem, DataRowView)
            If selectedRow IsNot Nothing AndAlso
               String.Equals(Convert.ToString(selectedRow("NumMatr")), matricule, StringComparison.Ordinal) Then
                For Each item As KeyValuePair(Of String, String) In updates
                    If String.IsNullOrEmpty(item.Value) Then
                        selectedRow.Row(item.Key) = DBNull.Value
                    Else
                        selectedRow.Row(item.Key) = item.Value
                    End If
                Next
            End If
            UpdateValidationState()
            MessageBox.Show("Les informations ont été enregistrées.", "Personnes à prévenir", MessageBoxButton.OK, MessageBoxImage.Information)
        Catch ex As Exception
            MessageBox.Show("La mise à jour a échoué : " & ex.Message, "Personnes à prévenir", MessageBoxButton.OK, MessageBoxImage.Error)
        End Try
    End Sub

    Private Async Sub btnExportExcel_Click(sender As Object, e As RoutedEventArgs) Handles btnExportExcel.Click
        StartExportProgress()
        Try
            Await Task.Delay(100)
            ExportDGtoExcel(DgPersonnes, "Personnes_a_prevenir", "Personnes à prévenir")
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

    Private Sub SubmitSearch() Handles tbxRecherche.SearchRequested
        ApplyAgentFilters()
    End Sub
End Class
