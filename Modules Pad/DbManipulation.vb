Imports System.Data
Imports System.Data.SQLite
Imports System.IO
Imports System.Text.RegularExpressions
'Imports System.Windows.Forms
Module DbManipulation
    Public Const DefaultSQLiteBusyTimeoutMilliseconds As Integer = 15000
    Public MyConnection As SQLiteConnection
    Public MyCommand As SQLiteCommand
    Public iConnectStr As String = "Data Source=" & DbPath & ";Version=3;"
    Public MyCmdStr As String = ""
    Public CmdStrTemp As String = ""
    Public TempTable As New DataTable
    Public iMinValue As Integer = 120
    Public iMaxValue As Integer = 250
    Public CasValidation As Integer = 0
    Public Event GeneralDatabaseChanged As EventHandler
    Private ReadOnly OfflineMergeExcludedTables As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase) From {
        "AnniversaireVu", "JOPE", "SessLog", "Lada", "LadaWet"
    }

    Public Function CanPerformOfflineDatabaseAction(actionType As String, entity As String) As Boolean
        If Not LocalModeBb Then Return True

        Dim normalizedAction As String = If(actionType, "").Trim().ToUpperInvariant()
        If (normalizedAction = "CREATE" OrElse normalizedAction = "INSERT" OrElse normalizedAction = "IMPORT") AndAlso
           Not String.IsNullOrWhiteSpace(entity) AndAlso
           Not OfflineMergeExcludedTables.Contains(entity.Trim()) Then
            Return True
        End If

        MessageBox.Show(
            "Cette action est bloquée en mode local pour éviter une modification qui ne serait pas reprise au retour en mode connecté." &
            Environment.NewLine & "Seules les créations et importations de nouveaux enregistrements (hors comptes, profils, sessions, journal et marqueurs d'anniversaire) pourront être fusionnées. Les modifications et suppressions sont désactivées.",
            "Action non disponible en mode local",
            MessageBoxButton.OK,
            MessageBoxImage.Warning)
        Return False
    End Function

    Private Function CanExecuteDatabaseMutationInCurrentMode(commandText As String,
                                                              connectionString As String) As Boolean
        If Not LocalModeBb Then Return True

        Dim connectionBuilder As SQLiteConnectionStringBuilder
        Try
            connectionBuilder = New SQLiteConnectionStringBuilder(connectionString)
        Catch ex As ArgumentException
            System.Diagnostics.Debug.WriteLine("Impossible d'identifier la base de l'action locale : " & ex.Message)
            Return True
        Catch ex As InvalidOperationException
            System.Diagnostics.Debug.WriteLine("Impossible d'identifier la base de l'action locale : " & ex.Message)
            Return True
        End Try
        If Not IsMainDatabasePath(connectionBuilder.DataSource) Then Return True

        Dim statement As Match = Regex.Match(
            If(commandText, ""),
            "^\s*(?<verb>INSERT(?:\s+OR\s+\w+)?\s+INTO|REPLACE\s+INTO|UPDATE|DELETE\s+FROM)\s+(?<table>\[[^\]]+\]|`[^`]+`|""[^""]+""|[A-Za-z_][A-Za-z0-9_$]*(?:\.(?:\[[^\]]+\]|`[^`]+`|""[^""]+""|[A-Za-z_][A-Za-z0-9_$]*))?)",
            RegexOptions.IgnoreCase Or RegexOptions.CultureInvariant)
        If statement.Success Then
            Dim action As String = statement.Groups("verb").Value.ToUpperInvariant()
            Dim tableName As String = statement.Groups("table").Value
            Dim qualifierIndex As Integer = tableName.LastIndexOf("."c)
            If qualifierIndex >= 0 Then tableName = tableName.Substring(qualifierIndex + 1)
            tableName = tableName.Trim()
            If tableName.Length >= 2 AndAlso
               ((tableName.StartsWith("[", StringComparison.Ordinal) AndAlso tableName.EndsWith("]", StringComparison.Ordinal)) OrElse
                (tableName.StartsWith("`", StringComparison.Ordinal) AndAlso tableName.EndsWith("`", StringComparison.Ordinal)) OrElse
                (tableName.StartsWith("""", StringComparison.Ordinal) AndAlso tableName.EndsWith("""", StringComparison.Ordinal))) Then
                tableName = tableName.Substring(1, tableName.Length - 2)
            End If

            If action = "UPDATE" AndAlso String.Equals(tableName, "SessLog", StringComparison.OrdinalIgnoreCase) Then
                Return True
            End If
            If action.StartsWith("INSERT", StringComparison.Ordinal) AndAlso
               Not action.Contains("REPLACE") AndAlso
               commandText.IndexOf("ON CONFLICT", StringComparison.OrdinalIgnoreCase) < 0 AndAlso
               Not OfflineMergeExcludedTables.Contains(tableName) Then
                Return CanPerformOfflineDatabaseAction("INSERT", tableName)
            End If
        End If

        Return CanPerformOfflineDatabaseAction("UPDATE", "Données existantes")
    End Function

    Public Function ResolveMainDatabaseConnectionString(connectionString As String,
                                                       useGeneralDatabase As Boolean) As String
        If String.IsNullOrWhiteSpace(connectionString) Then Return connectionString

        Dim builder As New SQLiteConnectionStringBuilder(connectionString)
        If Not LocalModeBb AndAlso
           Not String.IsNullOrWhiteSpace(DbPath) AndAlso
           Not String.IsNullOrWhiteSpace(DbPathGeneral) Then
            Dim requestedPath As String = builder.DataSource
            If IsMainDatabasePath(requestedPath) Then
                builder.DataSource = If(useGeneralDatabase, DbPathGeneral, DbPath)
            End If
        End If

        builder.BusyTimeout = Math.Max(builder.BusyTimeout, DefaultSQLiteBusyTimeoutMilliseconds)
        Return builder.ToString()
    End Function

    Public Sub NotifyGeneralDatabaseChanged()
        RaiseEvent GeneralDatabaseChanged(Nothing, EventArgs.Empty)
    End Sub

    Private Function IsMainDatabasePath(databasePath As String) As Boolean
        If String.IsNullOrWhiteSpace(databasePath) Then Return False

        Dim knownPaths As String() = {DbPath, DbPathGeneral, "C:\LkyRess\ManA.sqlite"}
        For Each knownPath As String In knownPaths
            If String.IsNullOrWhiteSpace(knownPath) Then Continue For
            Try
                If String.Equals(Path.GetFullPath(databasePath),
                                 Path.GetFullPath(knownPath),
                                 StringComparison.OrdinalIgnoreCase) Then Return True
            Catch ex As ArgumentException
                System.Diagnostics.Debug.WriteLine("Chemin SQLite invalide pendant le routage : " & ex.Message)
            Catch ex As NotSupportedException
                System.Diagnostics.Debug.WriteLine("Chemin SQLite non pris en charge pendant le routage : " & ex.Message)
            End Try
        Next
        Return False
    End Function

    Public Enum FonctonStat
        Max
        Min
        Somme
        Moyenne
    End Enum

    Private Function BeginDataLoadIndicator() As MainWindow
        Dim app = Application.Current
        If app Is Nothing Then Return Nothing

        Dim mainWindow As MainWindow = Nothing
        Dim findMainWindow As Action =
            Sub()
                For Each window As Window In app.Windows
                    mainWindow = TryCast(window, MainWindow)
                    If mainWindow IsNot Nothing Then Exit For
                Next
            End Sub
        If app.Dispatcher.CheckAccess() Then
            findMainWindow()
        Else
            app.Dispatcher.Invoke(findMainWindow)
        End If

        If mainWindow IsNot Nothing Then mainWindow.BeginDatabaseLoading()
        Return mainWindow
    End Function

    Private Sub EndDataLoadIndicator(mainWindow As MainWindow)
        If mainWindow IsNot Nothing Then mainWindow.EndDatabaseLoading()
    End Sub

    Public Function LoadPrimSettings() As Boolean
        LoadPrimSettings = False
        DbPathGeneral = PaphBackUp()
        Dim iStrConx As String = "Data Source=C:\LkyRess\MySet.sqlite;Version=3;"
        'iConnectStr = "Data Source=C:\LkyRess\MySet.sqlite;Version=3;"
        MyCmdStr = " Select s.NomSociete, s.Sigle, s.Adresse, s.VilleSiege,s.PaysSiege, s.Telephone, s.CodePostal, s.NumFiscal,s.NumRCom,s.NumSocial,s.MailAdress,s.WebSite,s.LogoPath"
        MyCmdStr += " from society s "
        MyCmdStr += " where s.idx=1"
        'MyCmdStr += " order by ag.NomPrenoms ; "
        Try
            Using iConnex As New SQLiteConnection(iStrConx)
                iConnex.Open()
                Using iCmd As New SQLiteCommand(MyCmdStr, iConnex)
                    Using iReader As SQLiteDataReader = iCmd.ExecuteReader
                        Do While iReader.Read
                            If Not IsDBNull(iReader(0)) Then
                                SocieteName = iReader(0)
                            Else
                                SocieteName = ""
                            End If
                            If Not IsDBNull(iReader(1)) Then
                                SocieteSigle = iReader(1)
                            Else
                                SocieteSigle = ""
                            End If
                            If Not IsDBNull(iReader(2)) Then
                                SocieteAdress = iReader(2)
                            Else
                                SocieteAdress = ""
                            End If
                            If Not IsDBNull(iReader(3)) Then
                                SocieteVille = iReader(3)
                            Else
                                SocieteVille = ""
                            End If
                            If Not IsDBNull(iReader(4)) Then
                                SocietePays = iReader(4)
                            Else
                                SocietePays = ""
                            End If
                            If Not IsDBNull(iReader(5)) Then
                                SocieteTelephone = iReader(5)
                            Else
                                SocieteTelephone = ""
                            End If
                            If Not IsDBNull(iReader(6)) Then
                                SocieteCodePostal = iReader(6)
                            Else
                                SocieteCodePostal = ""
                            End If
                            If Not IsDBNull(iReader(7)) Then
                                SocieteNIF = iReader(7)
                            Else
                                SocieteNIF = ""
                            End If
                            If Not IsDBNull(iReader(8)) Then
                                SocieteNCNSS = iReader(8)
                            Else
                                SocieteNCNSS = ""
                            End If
                            If Not IsDBNull(iReader(9)) Then
                                SocieteNRCCM = iReader(9)
                            Else
                                SocieteNRCCM = ""
                            End If
                            If Not IsDBNull(iReader(10)) Then
                                SocieteMail = iReader(10)
                            Else
                                SocieteMail = ""
                            End If
                            If Not IsDBNull(iReader(11)) Then
                                SocieteWebSite = iReader(11)
                            Else
                                SocieteWebSite = ""
                            End If
                            If Not IsDBNull(iReader(12)) Then
                                If File.Exists(iReader(12)) Then
                                    SocieteLogoPath = iReader(12)
                                Else
                                    SocieteLogoPath = My.Application.Info.DirectoryPath & "\MyIco.png"
                                End If
                            Else
                                'SocieteLogoPath = My.Application.Info.DirectoryPath & "\JPB\ManAps\ManAps_JPG.jpg"
                            End If

                            LoadPrimSettings = True
                        Loop

                    End Using
                End Using
            End Using
        Catch ex As Exception
            MsgBox(ex.Message)
            LoadPrimSettings = False
        End Try
    End Function

    Public Function LoadDataSettings() As Boolean
        LoadDataSettings = False
        DbPathGeneral = PaphBackUp()
        Dim iStrConx As String = "Data Source=C:\LkyRess\MySet.sqlite;Version=3;"
        'iConnectStr = "Data Source=C:\LkyRess\MySet.sqlite;Version=3;"
        MyCmdStr = " Select DBpathG, BckUpDir, AgeRetraite, AgeMinEmbauche,"
        MyCmdStr += " date(DateCreationSociete),DateDebutEtatFinancierMensuel,DateFinEtatFinancierMensuel,NbJrDeCongeMensuel, "
        MyCmdStr += " MontantSalaireBase,MontantSMIG,MontantSalaireNet, "
        MyCmdStr += " TauxCNSSpatronal,TauxCNSSemploye,TauxIRPP, "
        MyCmdStr += " FacturePUsociete,FacturePUparticurier,FacturePUminimum, "
        MyCmdStr += " TauxTVA,TauxReduction" 'TauxIRPP "
        MyCmdStr += " from Sets s "
        MyCmdStr += " where IdSet=1"
        'MyCmdStr += " order by ag.NomPrenoms ; "
        Try
            Using iConnex As New SQLiteConnection(iStrConx)
                iConnex.Open()
                Using iCmd As New SQLiteCommand(MyCmdStr, iConnex)
                    Using iReader As SQLiteDataReader = iCmd.ExecuteReader
                        Do While iReader.Read
                            If Not IsDBNull(iReader(0)) Then
                                DbPathGeneral = iReader(0)
                            Else
                                ' DbPathGeneral = ""
                            End If
                            If Not IsDBNull(iReader(1)) Then
                                BUDirPath = iReader(1)
                            Else
                                ' SocieteSigle = ""
                            End If
                            If Not IsDBNull(iReader(2)) Then
                                AgeRetraite = iReader(2)
                            Else
                                'SocieteAdress = ""
                            End If
                            If Not IsDBNull(iReader(3)) Then
                                AgeMinEmbauche = iReader(3)
                            Else
                                'SocieteVille = ""
                            End If
                            If Not IsDBNull(iReader(4)) Then
                                DateCreationSociete = CDate(iReader(4))
                            Else
                                'SocietePays = ""
                            End If
                            If Not IsDBNull(iReader(5)) Then
                                DateDebutEtatFinancierMensuel = iReader(5)
                            Else
                                'SocieteTelephone = ""
                            End If
                            If Not IsDBNull(iReader(6)) Then
                                DateFinEtatFinancierMensuel = iReader(6)
                            Else
                                'SocieteCodePostal = ""
                            End If
                            If Not IsDBNull(iReader(7)) Then
                                NbJrDeCongeMensuel = iReader(7)
                            Else
                                'SocieteNIF = ""
                            End If
                            If Not IsDBNull(iReader(8)) Then
                                MontantSalaireBase = iReader(8)
                            Else
                                'SocieteNCNSS = ""
                            End If
                            If Not IsDBNull(iReader(9)) Then
                                MontantSMIG = iReader(9)
                            Else
                                'SocieteNRCCM = ""
                            End If
                            If Not IsDBNull(iReader(10)) Then
                                MontantSalaireNet = iReader(10)
                            Else
                                'SocieteMail = ""
                            End If
                            If Not IsDBNull(iReader(11)) Then
                                TauxCNSSpatronal = iReader(11)
                            Else
                                'SocieteWebSite = ""
                            End If
                            If Not IsDBNull(iReader(12)) Then
                                TauxCNSSemploye = iReader(12)
                            Else
                                'SocieteLogoPath = My.Application.Info.DirectoryPath & "\JPB\ManAps\ManAps_JPG.jpg"
                            End If
                            If Not IsDBNull(iReader(13)) Then
                                TauxIRPP = iReader(13)
                            Else
                                'SocieteLogoPath = My.Application.Info.DirectoryPath & "\JPB\ManAps\ManAps_JPG.jpg"
                            End If
                            If Not IsDBNull(iReader(14)) Then
                                FacturePUsociete = iReader(14)
                            Else
                                'SocieteLogoPath = My.Application.Info.DirectoryPath & "\JPB\ManAps\ManAps_JPG.jpg"
                            End If
                            If Not IsDBNull(iReader(15)) Then
                                FacturePUparticurier = iReader(15)
                            Else
                                'SocieteLogoPath = My.Application.Info.DirectoryPath & "\JPB\ManAps\ManAps_JPG.jpg"
                            End If
                            If Not IsDBNull(iReader(16)) Then
                                FacturePUminimum = iReader(16)
                            Else
                                'SocieteLogoPath = My.Application.Info.DirectoryPath & "\JPB\ManAps\ManAps_JPG.jpg"
                            End If
                            If Not IsDBNull(iReader(17)) Then
                                TauxTVA = iReader(17)
                            Else
                                'SocieteLogoPath = My.Application.Info.DirectoryPath & "\JPB\ManAps\ManAps_JPG.jpg"
                            End If
                            If Not IsDBNull(iReader(18)) Then
                                TauxReduction = iReader(18)
                            Else
                                'SocieteLogoPath = My.Application.Info.DirectoryPath & "\JPB\ManAps\ManAps_JPG.jpg"
                            End If

                            LoadDataSettings = True
                        Loop

                    End Using
                End Using
            End Using
        Catch ex As Exception
            System.Diagnostics.Debug.WriteLine("Impossible de charger les paramètres : " & ex.ToString())
            MsgBox("Les paramètres n'ont pas pu être chargés. Vérifiez la base de données ou contactez l'assistance.")
            LoadDataSettings = False
        End Try
    End Function

    Public Function ReadConfiguredGeneralDatabasePath() As String
        Const settingsDatabasePath As String = "C:\LkyRess\MySet.sqlite"
        If Not File.Exists(settingsDatabasePath) Then
            Throw New FileNotFoundException("La base locale de paramètres est introuvable.", settingsDatabasePath)
        End If

        Using connection As New SQLiteConnection("Data Source=" & settingsDatabasePath & ";Version=3;Read Only=True;")
            connection.Open()
            Using command As New SQLiteCommand(
                "SELECT s.DBpathG FROM sets s WHERE s.IdSet=1;", connection)
                Dim configuredPath As String = Convert.ToString(command.ExecuteScalar()).Trim()

                'DbPathGeneral = PaphBackUp()

                If String.IsNullOrWhiteSpace(configuredPath) Then
                    Throw New InvalidOperationException("Le chemin DBpathG n'est pas renseigné dans MySet.sqlite pour IdSet=1.")
                End If
                Return Path.GetFullPath(configuredPath)
            End Using
        End Using
    End Function

    Public Function GetConfiguredBackupDirectory() As String
        Const settingsDatabasePath As String = "C:\LkyRess\MySet.sqlite"
        If Not File.Exists(settingsDatabasePath) Then
            Throw New FileNotFoundException("La base locale de paramètres est introuvable.", settingsDatabasePath)
        End If

        Using connection As New SQLiteConnection("Data Source=" & settingsDatabasePath & ";Version=3;Read Only=True;")
            connection.Open()
            Using command As New SQLiteCommand(
                "SELECT s.BckUpDir FROM sets s WHERE s.IdSet=1;", connection)
                Dim configuredDirectory As String = Convert.ToString(command.ExecuteScalar()).Trim()
                If String.IsNullOrWhiteSpace(configuredDirectory) Then
                    Throw New InvalidOperationException("Le dossier BckUpDir n'est pas renseigné dans MySet.sqlite pour IdSet=1.")
                End If

                BUDirPath = Path.GetFullPath(configuredDirectory)
                Return BUDirPath
            End Using
        End Using
    End Function

    Public Function PaphBackUp(Optional iConnectStr As String = "Data Source=C:\LkyRess\MySet.sqlite;Version=3;") As String
        Dim configuredDatabasePath As String = Nothing
        PaphBackUp = DbPathGeneral

        If String.Equals(iConnectStr,
                         "Data Source=C:\LkyRess\MySet.sqlite;Version=3;",
                         StringComparison.OrdinalIgnoreCase) Then
            Try
                Return ReadConfiguredGeneralDatabasePath()
            Catch ex As Exception
                System.Diagnostics.Debug.WriteLine("Impossible de lire DBpathG dans MySet.sqlite : " & ex.Message)
                Return PaphBackUp
            End Try
        End If

        Dim iCmdStr As String = "SELECT s.DBpathG FROM sets s WHERE s.IdSet=1;"
        Try
            Using iconexion As New SQLiteConnection(iConnectStr)
                iconexion.Open()
                Using icmd As New SQLiteCommand(iCmdStr, iconexion)
                    Using iReader As SQLiteDataReader = icmd.ExecuteReader
                        If iReader.Read() AndAlso Not IsDBNull(iReader(0)) Then
                            configuredDatabasePath = Convert.ToString(iReader(0)).Trim()
                        End If
                    End Using
                End Using
            End Using
        Catch ex As Exception
            System.Diagnostics.Debug.WriteLine("Impossible de lire le chemin de la base générale dans MySet.sqlite : " & ex.Message)
        End Try
        If Not String.IsNullOrWhiteSpace(configuredDatabasePath) Then
            PaphBackUp = configuredDatabasePath
        End If
    End Function

    Public Function IsSQLiteDatabaseHealthy(databasePath As String, ByRef errorMessage As String) As Boolean
        errorMessage = ""
        If String.IsNullOrWhiteSpace(databasePath) OrElse Not File.Exists(databasePath) Then
            errorMessage = "Le fichier de base de données est introuvable."
            Return False
        End If

        Try
            Dim connectionString As New SQLiteConnectionStringBuilder With {
                .DataSource = databasePath,
                .Version = 3,
                .ReadOnly = True,
                .BusyTimeout = DefaultSQLiteBusyTimeoutMilliseconds
            }
            Using connection As New SQLiteConnection(connectionString.ToString())
                connection.Open()
                Using command As New SQLiteCommand("PRAGMA quick_check;", connection)
                    Dim result As String = Convert.ToString(command.ExecuteScalar())
                    If Not String.Equals(result, "ok", StringComparison.OrdinalIgnoreCase) Then
                        errorMessage = If(String.IsNullOrWhiteSpace(result), "Le contrôle SQLite n'a renvoyé aucun résultat.", result)
                        Return False
                    End If
                End Using
            End Using
            Return True
        Catch ex As Exception
            errorMessage = ex.Message
            Return False
        End Try
    End Function

    Public Sub CreateValidatedSQLiteSnapshot(sourcePath As String, destinationPath As String)
        Dim fullSourcePath As String = Path.GetFullPath(sourcePath)
        Dim fullDestinationPath As String = Path.GetFullPath(destinationPath)
        If String.Equals(fullSourcePath, fullDestinationPath, StringComparison.OrdinalIgnoreCase) Then
            Throw New InvalidOperationException("La source et la destination de la copie SQLite sont identiques.")
        End If

        Dim destinationDirectory As String = Path.GetDirectoryName(fullDestinationPath)
        If String.IsNullOrWhiteSpace(destinationDirectory) Then
            Throw New InvalidOperationException("Le dossier de destination de la base SQLite est invalide.")
        End If
        Directory.CreateDirectory(destinationDirectory)

        Dim temporaryPath As String = Path.Combine(
            destinationDirectory,
            Path.GetFileName(fullDestinationPath) & "." & Guid.NewGuid().ToString("N") & ".tmp")

        Try
            SQLiteConnection.CreateFile(temporaryPath)
            Dim sourceConnectionString As New SQLiteConnectionStringBuilder With {
                .DataSource = fullSourcePath,
                .Version = 3,
                .ReadOnly = True,
                .BusyTimeout = DefaultSQLiteBusyTimeoutMilliseconds
            }
            Using source As New SQLiteConnection(sourceConnectionString.ToString())
                source.Open()
                Using checkCommand As New SQLiteCommand("PRAGMA quick_check;", source)
                    Dim checkResult As String = Convert.ToString(checkCommand.ExecuteScalar())
                    If Not String.Equals(checkResult, "ok", StringComparison.OrdinalIgnoreCase) Then
                        Throw New InvalidDataException("La base SQLite source est invalide : " & checkResult)
                    End If
                End Using

                Using destination As New SQLiteConnection("Data Source=" & temporaryPath & ";Version=3;")
                    destination.Open()
                    source.BackupDatabase(destination, "main", "main", -1, Nothing, 1000)
                End Using
            End Using

            Dim validationError As String = Nothing
            If Not IsSQLiteDatabaseHealthy(temporaryPath, validationError) Then
                Throw New InvalidDataException("La copie SQLite temporaire est invalide : " & validationError)
            End If

            If File.Exists(fullDestinationPath) Then
                File.Replace(temporaryPath, fullDestinationPath, Nothing)
            Else
                File.Move(temporaryPath, fullDestinationPath)
            End If
        Finally
            If File.Exists(temporaryPath) Then
                Try
                    File.Delete(temporaryPath)
                Catch ex As Exception
                    System.Diagnostics.Debug.WriteLine("Impossible de supprimer la copie SQLite temporaire : " & ex.Message)
                End Try
            End If
        End Try
    End Sub

    Public Function MergeMissingSQLiteRecords(localDatabasePath As String,
                                              generalDatabasePath As String) As Long
        Dim localPath As String = Path.GetFullPath(localDatabasePath)
        Dim generalPath As String = Path.GetFullPath(generalDatabasePath)
        If String.Equals(localPath, generalPath, StringComparison.OrdinalIgnoreCase) Then
            Throw New InvalidOperationException("La base locale et la base générale désignent le même fichier.")
        End If

        Dim generalConnectionString As New SQLiteConnectionStringBuilder With {
            .DataSource = generalPath,
            .Version = 3,
            .BusyTimeout = DefaultSQLiteBusyTimeoutMilliseconds
        }
        Using connection As New SQLiteConnection(generalConnectionString.ToString())
            connection.Open()
            Using command As New SQLiteCommand("PRAGMA foreign_keys = ON;", connection)
                command.ExecuteNonQuery()
            End Using
            Using attachCommand As New SQLiteCommand("ATTACH DATABASE @localPath AS localdb;", connection)
                attachCommand.Parameters.AddWithValue("@localPath", localPath)
                attachCommand.ExecuteNonQuery()
            End Using

            Dim insertedRows As Long = 0
            Using transaction As SQLiteTransaction = connection.BeginTransaction()
                Using command As New SQLiteCommand("PRAGMA defer_foreign_keys = ON;", connection, transaction)
                    command.ExecuteNonQuery()
                End Using
                Dim existingForeignKeyViolations As Dictionary(Of String, Long) =
                    GetSQLiteForeignKeyViolationCounts(connection, transaction)

                Dim localTables As List(Of String) =
                    GetSQLiteTableNames(connection, transaction, "localdb")
                Dim generalTables As New HashSet(Of String)(
                    GetSQLiteTableNames(connection, transaction, "main"),
                    StringComparer.OrdinalIgnoreCase)

                For Each tableName As String In localTables
                    If OfflineMergeExcludedTables.Contains(tableName) Then Continue For

                    Dim localRowCount As Long = CountSQLiteRows(connection, transaction, "localdb", tableName)
                    If localRowCount = 0 Then Continue For
                    If Not generalTables.Contains(tableName) Then
                        Throw New InvalidOperationException(
                            "La table locale « " & tableName & " » n'existe pas dans la base générale.")
                    End If

                    Dim localSchema = GetSQLiteTableSchema(connection, transaction, "localdb", tableName)
                    Dim generalSchema = GetSQLiteTableSchema(connection, transaction, "main", tableName)
                    Dim localColumns As New HashSet(Of String)(localSchema.Item1, StringComparer.OrdinalIgnoreCase)
                    Dim generalColumns As New HashSet(Of String)(generalSchema.Item1, StringComparer.OrdinalIgnoreCase)
                    Dim keyColumns As List(Of String) = generalSchema.Item2
                    If keyColumns.Count = 0 OrElse keyColumns.Any(
                        Function(columnName) Not localColumns.Contains(columnName)) Then
                        Throw New InvalidOperationException(
                            "La table « " & tableName & " » ne possède pas de clé primaire compatible pour une fusion sûre.")
                    End If

                    Dim sharedColumns As List(Of String) =
                        generalSchema.Item1.Where(Function(columnName) localColumns.Contains(columnName)).ToList()
                    If keyColumns.Any(Function(columnName) Not generalColumns.Contains(columnName)) OrElse
                       keyColumns.Any(Function(columnName) Not sharedColumns.Contains(columnName, StringComparer.OrdinalIgnoreCase)) Then
                        Throw New InvalidOperationException(
                            "Les colonnes de clé primaire de la table « " & tableName & " » ne sont pas compatibles.")
                    End If

                    Dim columnList As String =
                        String.Join(", ", sharedColumns.Select(Function(columnName) QuoteSQLiteIdentifier(columnName)))
                    Dim selectColumns As String =
                        String.Join(", ", sharedColumns.Select(
                            Function(columnName) "localRow." & QuoteSQLiteIdentifier(columnName)))
                    Dim keyMatch As String =
                        String.Join(" AND ", keyColumns.Select(
                            Function(columnName) "generalRow." & QuoteSQLiteIdentifier(columnName) &
                                                 " IS localRow." & QuoteSQLiteIdentifier(columnName)))
                    Dim mergeSql As String =
                        "INSERT INTO main." & QuoteSQLiteIdentifier(tableName) & " (" & columnList & ") " &
                        "SELECT " & selectColumns & " FROM localdb." & QuoteSQLiteIdentifier(tableName) & " AS localRow " &
                        "WHERE NOT EXISTS (SELECT 1 FROM main." & QuoteSQLiteIdentifier(tableName) &
                        " AS generalRow WHERE " & keyMatch & ");"
                    Using mergeCommand As New SQLiteCommand(mergeSql, connection, transaction)
                        insertedRows += mergeCommand.ExecuteNonQuery()
                    End Using
                Next

                Dim mergedForeignKeyViolations As Dictionary(Of String, Long) =
                    GetSQLiteForeignKeyViolationCounts(connection, transaction)
                For Each violation As KeyValuePair(Of String, Long) In mergedForeignKeyViolations
                    Dim existingCount As Long = 0
                    existingForeignKeyViolations.TryGetValue(violation.Key, existingCount)
                    If violation.Value > existingCount Then
                        Dim violationDetails As String() = violation.Key.Split(ChrW(0))
                        Throw New InvalidOperationException(
                            "La fusion ajouterait une référence invalide dans la table « " &
                            violationDetails(0) & " ». Aucune donnée n'a été fusionnée.")
                    End If
                Next
                transaction.Commit()
            End Using
            Return insertedRows
        End Using
    End Function

    Private Function GetSQLiteForeignKeyViolationCounts(connection As SQLiteConnection,
                                                        transaction As SQLiteTransaction) As Dictionary(Of String, Long)
        Dim violationCounts As New Dictionary(Of String, Long)(StringComparer.Ordinal)
        Using command As New SQLiteCommand("PRAGMA main.foreign_key_check;", connection, transaction)
            Using reader As SQLiteDataReader = command.ExecuteReader()
                While reader.Read()
                    Dim violationKey As String =
                        Convert.ToString(reader("table")) & ChrW(0) &
                        Convert.ToString(reader("parent")) & ChrW(0) &
                        Convert.ToString(reader("fkid"))
                    Dim currentCount As Long = 0
                    violationCounts.TryGetValue(violationKey, currentCount)
                    violationCounts(violationKey) = currentCount + 1
                End While
            End Using
        End Using
        Return violationCounts
    End Function

    Private Function GetSQLiteTableNames(connection As SQLiteConnection,
                                         transaction As SQLiteTransaction,
                                         schemaName As String) As List(Of String)
        Dim tableNames As New List(Of String)
        Using command As New SQLiteCommand(
            "SELECT name FROM " & schemaName & ".sqlite_master " &
            "WHERE type='table' AND name NOT LIKE 'sqlite_%' ORDER BY name;",
            connection,
            transaction)
            Using reader As SQLiteDataReader = command.ExecuteReader()
                While reader.Read()
                    tableNames.Add(Convert.ToString(reader("name")))
                End While
            End Using
        End Using
        Return tableNames
    End Function

    Private Function CountSQLiteRows(connection As SQLiteConnection,
                                     transaction As SQLiteTransaction,
                                     schemaName As String,
                                     tableName As String) As Long
        Using command As New SQLiteCommand(
            "SELECT COUNT(*) FROM " & schemaName & "." & QuoteSQLiteIdentifier(tableName) & ";",
            connection,
            transaction)
            Return Convert.ToInt64(command.ExecuteScalar())
        End Using
    End Function

    Private Function GetSQLiteTableSchema(connection As SQLiteConnection,
                                          transaction As SQLiteTransaction,
                                          schemaName As String,
                                          tableName As String) As Tuple(Of List(Of String), List(Of String))
        Dim columns As New List(Of String)
        Dim primaryKeyColumns As New SortedDictionary(Of Integer, String)
        Using command As New SQLiteCommand(
            "PRAGMA " & schemaName & ".table_info(" & QuoteSQLiteIdentifier(tableName) & ");",
            connection,
            transaction)
            Using reader As SQLiteDataReader = command.ExecuteReader()
                While reader.Read()
                    Dim columnName As String = Convert.ToString(reader("name"))
                    columns.Add(columnName)
                    Dim primaryKeyOrder As Integer = Convert.ToInt32(reader("pk"))
                    If primaryKeyOrder > 0 Then primaryKeyColumns.Add(primaryKeyOrder, columnName)
                End While
            End Using
        End Using
        Return Tuple.Create(columns, primaryKeyColumns.Values.ToList())
    End Function

    Private Function QuoteSQLiteIdentifier(identifier As String) As String
        Return """" & identifier.Replace("""", """""") & """"
    End Function

    Public Function isLocalModeDd() As Boolean
        Return LocalModeBb
    End Function
    Public Function AgentAffiche(Optional MyDateFormat As String = "yyyy-MM-dd") As DataTable
        'MyDtable.Columns.Clear()
        Dim MyDtable As New DataTable
        iConnectStr = "Data Source=" & DbPath & ";Version=3;"
        MyCmdStr = " Select ag.NomPrenoms As [Nom & prénons(s)], ag.Sexe As Sexe , af.SiteAffect As Site , ag.Contacts , ag.NumMatr [N° Matricule], sit.Localisation As Ville, ag.Fonction, format(af.DateAffect) DebutAffectation"
        MyCmdStr += " from agents ag join affectation af On ag.NomPrenoms =af.AgentAffect join siteaffectation sit On sit.NomSite=af.SiteAffect "
        MyCmdStr += " where af.FinAffect >='" & Today.ToString("yyyy-MM-dd") & "' "
        MyCmdStr += " order by ag.NomPrenoms ; "

        Dim loadingWindow = BeginDataLoadIndicator()
        Try
            Using MyConnect As New SQLiteConnection(ResolveMainDatabaseConnectionString(iConnectStr, False))
                MyConnect.Open()
                Using myCommand As New SQLiteCommand(MyCmdStr, MyConnect)
                    Using myReader As SQLiteDataReader = myCommand.ExecuteReader
                        MyDtable.Columns.Add("Nom & prénons(s)")
                        MyDtable.Columns.Add("Sexe")
                        MyDtable.Columns.Add("Site")
                        MyDtable.Columns.Add("Contacts")
                        MyDtable.Columns.Add("N° Matricule")
                        MyDtable.Columns.Add("Ville")
                        MyDtable.Columns.Add("Fonction")
                        MyDtable.Columns.Add("Début affect")
                        While myReader.Read
                            Dim myvalue As Object
                            If Not IsDBNull(myReader(7)) Then
                                Try
                                    myvalue = Convert.ToDateTime(myReader(7)).ToString(MyDateFormat)
                                Catch ex As Exception
                                    myvalue = "1900/01/01"
                                End Try
                            Else
                                myvalue = "1900/01/01"
                            End If
                            MyDtable.Rows.Add(myReader(0), myReader(1), myReader(2), myReader(3), myReader(4), myReader(5), myReader(7), myvalue)
                        End While
                    End Using
                End Using
            End Using
        Catch ex As Exception
            MsgBox(ex.Message)
            'AgentAffiche = False
        Finally
            EndDataLoadIndicator(loadingWindow)
        End Try
        Return MyDtable
    End Function
    Public Function EvolTrimEffectif(DateReference As Date, Optional NbMois As Integer = 3, Optional ConnexStr As String = "Data Source=C:\LkyRess\ManA.sqlite;Version=3;") As DataTable
        Dim MyDtable As New DataTable
        MyDtable.Columns.Add("ELEMENTS")
        For idx As Integer = (NbMois - 1) To 0 Step -1
            MyDtable.Columns.Add(UCase(DateReference.AddMonths(-idx).ToString("MMMM yyyy")))
        Next
        iMinValue = 0
        iMaxValue = 0

        Dim loadingWindow = BeginDataLoadIndicator()
        Try
            MyDtable.Rows.Add("Nb d'agents")
            MyDtable.Rows.Add("Nb d'entrées")
            MyDtable.Rows.Add("Nb de sorties")
            For columnIndex As Integer = 1 To NbMois
                MyDtable.Rows(0)(columnIndex) = 0
                MyDtable.Rows(1)(columnIndex) = 0
                MyDtable.Rows(2)(columnIndex) = 0
            Next

            If NbMois > 0 Then
                Dim query As New Text.StringBuilder("SELECT ")
                For monthOffset As Integer = 0 To NbMois - 1
                    If monthOffset > 0 Then query.Append(", ")
                    query.Append(
                        $"COUNT(CASE WHEN a.DateEntree <= @end{monthOffset} AND a.DateEntree NOT LIKE '' THEN 1 END) " &
                        $"- COUNT(CASE WHEN a.DateSortie <= @end{monthOffset} AND a.DateSortie NOT LIKE '' THEN 1 END) " &
                        $"+ COUNT(CASE WHEN a.DateSortie < @end{monthOffset} AND a.DateSortie >= @start{monthOffset} THEN 1 END) AS AgentCount{monthOffset}, " &
                        $"COUNT(CASE WHEN a.DateEntree <= @end{monthOffset} AND a.DateEntree >= @start{monthOffset} THEN 1 END) AS EntryCount{monthOffset}, " &
                        $"COUNT(CASE WHEN a.DateSortie <= @end{monthOffset} AND a.DateSortie >= @start{monthOffset} THEN 1 END) AS ExitCount{monthOffset}")
                Next
                query.Append(" FROM agents a")

                Using connection As New SQLiteConnection(ResolveMainDatabaseConnectionString(ConnexStr, False))
                    connection.Open()
                    Using command As New SQLiteCommand(query.ToString(), connection)
                        For monthOffset As Integer = 0 To NbMois - 1
                            Dim monthDate As Date = DateReference.AddMonths(-monthOffset)
                            command.Parameters.AddWithValue(
                                "@start" & monthOffset,
                                DebutDuMois(monthDate).ToString("yyyy-MM-dd"))
                            command.Parameters.AddWithValue(
                                "@end" & monthOffset,
                                FinDuMois(monthDate).ToString("yyyy-MM-dd"))
                        Next

                        Using reader As SQLiteDataReader = command.ExecuteReader()
                            If reader.Read() Then
                                For monthOffset As Integer = 0 To NbMois - 1
                                    Dim columnIndex As Integer = NbMois - monthOffset
                                    Dim agentCount As Integer = Convert.ToInt32(reader("AgentCount" & monthOffset))
                                    MyDtable.Rows(0)(columnIndex) = agentCount
                                    MyDtable.Rows(1)(columnIndex) = Convert.ToInt32(reader("EntryCount" & monthOffset))
                                    MyDtable.Rows(2)(columnIndex) = Convert.ToInt32(reader("ExitCount" & monthOffset))

                                    If iMinValue >= agentCount Then iMinValue = agentCount
                                    If iMaxValue <= agentCount Then iMaxValue = agentCount
                                Next
                            End If
                        End Using
                    End Using
                End Using
            End If
        Catch ex As Exception
            MsgBox(ex.Message)
        Finally
            EndDataLoadIndicator(loadingWindow)
        End Try
        EvolTrimEffectif = MyDtable

    End Function

    Public Function ClientAffiche() As Boolean
        If File.Exists(Path.Combine(UserPath, "ManA.sqlite")) Then DbPath = Path.Combine(UserPath, "ManA.sqlite") 'MyConxStr = $"Data Source={Path.Combine(UserPath, "ManA.sqlite")};Version=3;"
        iConnectStr = "Data Source=" & DbPath & ";Version=3;"

        MyCmdStr = "select sit.Client, count(*) as [Nb d'Agent], format(sit.DateCreation) as [début collab] "
        MyCmdStr += " from siteaffectation  sit join affectation af on sit.NomSite=af.SiteAffect "
        MyCmdStr += " where af.FinAffect>='" & Today.ToString("yyyy-MM-dd") & "' "
        MyCmdStr += " group by sit.Client  "
        MyCmdStr += " order by sit.Client  "

        Dim loadingWindow = BeginDataLoadIndicator()
        Try
            ClientDTable = LoadDataTable(MyCmdStr)
            ClientAffiche = True

        Catch ex As Exception
            MsgBox(ex.Message)
            ClientAffiche = False
        Finally
            EndDataLoadIndicator(loadingWindow)
        End Try
    End Function

    Public Function ClientInactifAffiche() As Boolean
        If File.Exists(Path.Combine(UserPath, "ManA.sqlite")) Then DbPath = Path.Combine(UserPath, "ManA.sqlite") 'MyConxStr = $"Data Source={Path.Combine(UserPath, "ManA.sqlite")};Version=3;"
        iConnectStr = "Data Source=" & DbPath & ";Version=3;"

        MyCmdStr = " select nomclient as Client, format(DateDebutCollabor) as Début, format(DateFinCollabor) as Fin, Ville "
        MyCmdStr += " FROM client "
        MyCmdStr += " WHERE actif =0 "
        MyCmdStr += " ORDER BY nomclient  "

        Dim loadingWindow = BeginDataLoadIndicator()
        Try
            TempTable = LoadDataTable(MyCmdStr)
            ClientInactifAffiche = True

        Catch ex As Exception
            MsgBox(ex.Message)
            ClientInactifAffiche = False
        Finally
            EndDataLoadIndicator(loadingWindow)
        End Try
    End Function

    Public Function ClientSearchAffiche(ByVal SearchKey As String) As DataTable
        Dim iTable As New DataTable

        If File.Exists(Path.Combine(UserPath, "ManA.sqlite")) Then DbPath = Path.Combine(UserPath, "ManA.sqlite") 'MyConxStr = $"Data Source={Path.Combine(UserPath, "ManA.sqlite")};Version=3;"
        iConnectStr = "Data Source=" & DbPath & ";Version=3;"

        MyCmdStr = "select sit.Client, count(*) as [Nb d'Agent], format(sit.DateCreation) as [début collab] "
        MyCmdStr += " from siteaffectation  sit join affectation af on sit.NomSite=af.SiteAffect "
        MyCmdStr += " where af.FinAffect>='" & Today.ToString("yyyy-MM-dd") & "' "
        MyCmdStr += "  And  sit.Client like  '%" & SearchKey & "%'"
        MyCmdStr += " group by sit.Client "
        MyCmdStr += " order by sit.Client  "
        Dim loadingWindow = BeginDataLoadIndicator()
        Try
            iTable = LoadDataTable(MyCmdStr)
        Catch ex As Exception
            MsgBox(ex.Message)
        Finally
            EndDataLoadIndicator(loadingWindow)
        End Try
        ClientSearchAffiche = iTable
    End Function
    Public Function ClientInactifSearchTable(ByVal SearchKey As String) As DataTable
        Dim iTable As New DataTable
        If File.Exists(Path.Combine(UserPath, "ManA.sqlite")) Then DbPath = Path.Combine(UserPath, "ManA.sqlite") 'MyConxStr = $"Data Source={Path.Combine(UserPath, "ManA.sqlite")};Version=3;"
        iConnectStr = "Data Source=" & DbPath & ";Version=3;"

        MyCmdStr = "select c.NomClient,format(c.DateDebutCollabor) as [début collab] ,format(c.DateFinCollabor) as [fin collab] ,c.Ville  from client c "
        MyCmdStr += " where c.actif=0" ' & Today.ToString("yyyy-MM-dd") & "' "
        MyCmdStr += "  And  (c.NomClient like  '%" & Apost(SearchKey) & "%'"
        MyCmdStr += "  or  c.Ville like  '%" & Apost(SearchKey) & "%')"
        MyCmdStr += " order by c.NomClient  "
        Try
            iTable = LoadDataTable(MyCmdStr)
        Catch ex As Exception
            MsgBox(ex.Message)
        End Try
        ClientInactifSearchTable = iTable
    End Function

    Public Function SturctureAffiche() As Boolean
        If File.Exists(Path.Combine(UserPath, "ManA.sqlite")) Then DbPath = Path.Combine(UserPath, "ManA.sqlite") 'MyConxStr = $"Data Source={Path.Combine(UserPath, "ManA.sqlite")};Version=3;"
        iConnectStr = "Data Source=" & DbPath & ";Version=3;"

        MyCmdStr = "select sit.Localisation ,  count (* ) as NbrAgent "
        MyCmdStr += " from affectation af  join siteaffectation sit on sit.NomSite=af.SiteAffect  "
        MyCmdStr += " where af.FinAffect>='" & Today.ToString("yyyy-MM-dd") & "' "
        MyCmdStr += " group by sit.Localisation  "
        MyCmdStr += " ORDER BY sit.Localisation  "

        Dim loadingWindow = BeginDataLoadIndicator()
        Try
            StructureDTable = LoadDataTable(MyCmdStr)
            SturctureAffiche = True
        Catch ex As Exception
            MsgBox(ex.Message)
            SturctureAffiche = False
        Finally
            EndDataLoadIndicator(loadingWindow)
        End Try
    End Function


    Public Function LoadDataTable(ByVal MyCommandString As String, Optional MyConxStr As String = "Data Source=C:\LkyRess\ManA.sqlite;Version=3;") As DataTable
        Dim result As New DataTable
        Dim loadingWindow = BeginDataLoadIndicator()
        Try
            Using connection As New SQLiteConnection(ResolveMainDatabaseConnectionString(MyConxStr, False))
                Using command As New SQLiteCommand(MyCommandString, connection)
                    Using adapter As New SQLiteDataAdapter(command)
                        connection.Open()
                        adapter.Fill(result)
                    End Using
                End Using
            End Using
        Catch ex As Exception
            MsgBox(ex.Message) ' & " => " & MyCommandString)
        Finally
            EndDataLoadIndicator(loadingWindow)
        End Try
        Return result
    End Function

    Public Function SaveNewData(ByVal iCommandString As String, Optional iConnectStr As String = "Data Source=C:\LkyRess\ManA.sqlite;Version=3;") As Boolean
        SaveNewData = False
        If Not CanExecuteDatabaseMutationInCurrentMode(iCommandString, iConnectStr) Then Return False
        Dim loadingWindow = BeginDataLoadIndicator()
        Try
            Dim writeConnectionString As String = ResolveMainDatabaseConnectionString(iConnectStr, True)
            Using iconnx As New SQLiteConnection(writeConnectionString)
                iconnx.Open()
                Using icmd As New SQLiteCommand(iCommandString, iconnx)
                    icmd.ExecuteNonQuery()
                    SaveNewData = True
                End Using
            End Using
            If Not LocalModeBb AndAlso IsMainDatabasePath(New SQLiteConnectionStringBuilder(writeConnectionString).DataSource) Then
                NotifyGeneralDatabaseChanged()
            End If
        Catch ex As Exception
            MsgBox(ex.Message)
            'MsgBox(ex.Message)
            SaveNewData = False
        Finally
            EndDataLoadIndicator(loadingWindow)
        End Try
    End Function


    Public Function MayStatVal(ByVal MyCommandString As String, Optional MyConxStr As String = "Data Source=C:\LkyRess\ManA.sqlite;Version=3;") As Decimal
        'iConnectStr = "Data Source=" & DbPath & ";Version=3;"
        Try
            Using iconexion As New SQLiteConnection(ResolveMainDatabaseConnectionString(MyConxStr, False))
                iconexion.Open()
                Using icmd As New SQLiteCommand(MyCommandString, iconexion)
                    MayStatVal = icmd.ExecuteScalar()
                End Using
            End Using

        Catch ex As Exception
            MayStatVal = 0
        End Try
    End Function
    Public Function MyStatValStr(ByVal MyCommandString As String, Optional MyConxStr As String = "Data Source=C:\LkyRess\ManA.sqlite;Version=3;") As String
        'iConnectStr = "Data Source=" & DbPath & ";Version=3;"
        Try
            Using iconexion As New SQLiteConnection(ResolveMainDatabaseConnectionString(MyConxStr, False))
                iconexion.Open()
                Using icmd As New SQLiteCommand(MyCommandString, iconexion)
                    MyStatValStr = icmd.ExecuteScalar()
                End Using
            End Using

        Catch ex As Exception
            MyStatValStr = ""
        End Try
    End Function
    Public Function AgeMax(Optional MyConxStr As String = "Data Source=C:\LkyRess\ManA.sqlite;Version=3;") As Decimal
        AgeMax = 0
        Dim MyString As String
        MyString = "select format(DateNaiss) as DateNaiss"
        MyString += " FROM agents "
        MyString += " WHERE Actif=1 order by DateNaiss limit 1 "
        Try
            Using iconexion As New SQLiteConnection(ResolveMainDatabaseConnectionString(MyConxStr, False))
                iconexion.Open()
                Using icmd As New SQLiteCommand(MyString, iconexion)
                    Dim iReader As SQLiteDataReader = icmd.ExecuteReader

                    While iReader.Read
                        If Not IsDBNull(iReader(0)) Then
                            Dim idate As Date = Convert.ToDateTime(iReader(0))
                            AgeMax = Today.Year - idate.Year
                        End If
                    End While
                End Using
            End Using
        Catch ex As Exception
            AgeMax = 0
            MsgBox(ex.Message)
        End Try

        'MyMax = MayStatVal(MyString)
    End Function
    Public Function AgeMin(Optional MyConxStr As String = "Data Source=C:\LkyRess\ManA.sqlite;Version=3;") As Decimal
        AgeMin = 0
        Dim MyString As String
        MyString = "select format(DateNaiss) as DateNaiss"
        MyString += " FROM agents "
        MyString += " WHERE Actif=1 order by DateNaiss desc limit 1 "
        Try
            Using iconexion As New SQLiteConnection(ResolveMainDatabaseConnectionString(MyConxStr, False))
                iconexion.Open()
                Using icmd As New SQLiteCommand(MyString, iconexion)
                    Dim iReader As SQLiteDataReader = icmd.ExecuteReader

                    While iReader.Read
                        If Not IsDBNull(iReader(0)) Then
                            Dim idate As Date = Convert.ToDateTime(iReader(0))
                            AgeMin = Today.Year - idate.Year
                        End If
                    End While
                End Using
            End Using
        Catch ex As Exception
            AgeMin = 0
            MsgBox(ex.Message)
        End Try

        'MyMax = MayStatVal(MyString)
    End Function
    Public Function AgeMoyAactif(Optional MyConxStr As String = "Data Source=C:\LkyRess\ManA.sqlite;Version=3;") As Decimal
        AgeMoyAactif = 0
        Dim MyString As String
        MyString = "select format(DateNaiss) as DateNaiss"
        MyString += " FROM agents "
        MyString += " WHERE Actif=1 "
        Try
            Using iconexion As New SQLiteConnection(ResolveMainDatabaseConnectionString(MyConxStr, False))
                iconexion.Open()
                Using icmd As New SQLiteCommand(MyString, iconexion)
                    Dim iReader As SQLiteDataReader = icmd.ExecuteReader
                    Dim NbElmt As Integer = 0
                    Dim Tages As Integer = 0
                    While iReader.Read
                        If Not IsDBNull(iReader(0)) Then
                            Dim idate As Date = Convert.ToDateTime(iReader(0))
                            'MsgBox()
                            Tages += (Today.Year - idate.Year)
                            NbElmt += 1
                        End If
                    End While
                    If NbElmt > 0 Then
                        AgeMoyAactif = Tages / NbElmt
                    Else
                        AgeMoyAactif = 0
                    End If
                End Using
            End Using
        Catch ex As Exception
            AgeMoyAactif = 0
            MsgBox(ex.Message)
        End Try

        'MyMax = MayStatVal(MyString)
    End Function

    Public Function NbClientInactif() As Decimal
        Dim MyString As String
        MyString = "select count (* )  "
        MyString += " from client where actif=0 "
        'MyString += " where af.FinAffect <'" & Today.ToString("yyyy-MM-dd") & "' "
        NbClientInactif = MayStatVal(MyString)
    End Function
    Public Function ListeSiteClient(NomClient As String, Optional ConnexStr As String = "Data Source=C:\LkyRess\ManA.sqlite;Version=3;") As String
        ListeSiteClient = ""
        If File.Exists(Path.Combine(UserPath, "ManA.sqlite")) Then ConnexStr = $"Data Source={Path.Combine(UserPath, "ManA.sqlite")};Version=3;"
        Dim iStr As String = "select c.NomSite,c.Actif from siteaffectation c where c.Client like '" & Apost(NomClient) & "' order by c.Actif desc, c.NomSite"
        If File.Exists(Path.Combine(UserPath, "ManA.sqlite")) Then ConnexStr = $"Data Source={Path.Combine(UserPath, "ManA.sqlite")};Version=3;"
        Using iconnx As New SQLiteConnection(ResolveMainDatabaseConnectionString(ConnexStr, False))
            iconnx.Open()
            Using icmd As New SQLiteCommand(iStr, iconnx)
                Dim iReader As SQLiteDataReader = icmd.ExecuteReader
                While iReader.Read
                    If Not IsDBNull(iReader(0)) Then
                        If iReader(1) Then
                            ListeSiteClient += iReader(0) & "   √" & Environment.NewLine
                        Else
                            ListeSiteClient += iReader(0) & Environment.NewLine
                        End If
                    End If
                End While
            End Using
        End Using
    End Function

    Public Function ListePosteSite(NomSite As String, Optional ConnexStr As String = "Data Source=C:\LkyRess\ManA.sqlite;Version=3;") As String
        ListePosteSite = ""
        Dim iStr As String = "select c.Designation,c.Actif,c.Code from Postes c where c.NomSite like '" & Apost(NomSite) & "' order by c.Actif desc, c.Designation"
        If File.Exists(Path.Combine(UserPath, "ManA.sqlite")) Then ConnexStr = $"Data Source={Path.Combine(UserPath, "ManA.sqlite")};Version=3;"
        Using iconnx As New SQLiteConnection(ResolveMainDatabaseConnectionString(ConnexStr, False))
            iconnx.Open()
            Using icmd As New SQLiteCommand(iStr, iconnx)
                Dim iReader As SQLiteDataReader = icmd.ExecuteReader
                While iReader.Read
                    If Not IsDBNull(iReader(0)) AndAlso Not IsDBNull(iReader(2)) Then
                        If iReader(1) Then
                            ListePosteSite += iReader(0) & " > " & iReader(2) & "   √" & Environment.NewLine
                        Else
                            ListePosteSite += iReader(0) & " > " & iReader(2) & Environment.NewLine
                        End If
                    End If
                End While
            End Using
        End Using
    End Function

    Public Function ListeAgentSite(NomSite As String, Optional ConnexStr As String = "Data Source=C:\LkyRess\ManA.sqlite;Version=3;") As String
        Dim iStr As String = "select distinct a.AgentAffect from Affectation a where a.SiteAffect = @site and a.AgentAffect is not null and a.FinAffect >= date() order by a.AgentAffect"
        Dim iWord As String = ""
        Using connection As New SQLiteConnection(ResolveMainDatabaseConnectionString(ConnexStr, False))
            connection.Open()
            Using command As New SQLiteCommand(iStr, connection)
                command.Parameters.AddWithValue("@site", NomSite)
                Using reader As SQLiteDataReader = command.ExecuteReader()
                    Dim iNb As Integer = 1
                    While reader.Read()
                        iWord &= Right("000" & iNb, 3) & ". " & reader(0).ToString() & Environment.NewLine
                        iNb += 1
                    End While
                End Using
            End Using
        End Using

        If iWord.Length > 0 Then
            iWord = iWord.Substring(0, iWord.Length - Environment.NewLine.Length)
        End If
        Return iWord
    End Function

    Public Function ListePosteClient(NomClient As String, Optional ConnexStr As String = "Data Source=C:\LkyRess\ManA.sqlite;Version=3;") As String
        ListePosteClient = ""
        Dim iStr As String = "select c.Designation||'  ('||c.Code||')',c.Actif from Postes c join siteaffectation s on s.NomSite=c.NomSite where s.Client='" & Apost(NomClient) & "' order by c.Actif desc, c.Designation"
        Try
            If File.Exists(Path.Combine(UserPath, "ManA.sqlite")) Then ConnexStr = $"Data Source={Path.Combine(UserPath, "ManA.sqlite")};Version=3;"
            Using iconnx As New SQLiteConnection(ResolveMainDatabaseConnectionString(ConnexStr, False))
                iconnx.Open()
                Using icmd As New SQLiteCommand(iStr, iconnx)
                    Dim iReader As SQLiteDataReader = icmd.ExecuteReader
                    Dim iNb As Integer = 1
                    While iReader.Read
                        If Not IsDBNull(iReader(0)) Then
                            If iReader(1) Then
                                ListePosteClient += Right("000" & iNb, 3) & ". " & iReader(0) & "   √" & Environment.NewLine
                                iNb += 1
                            Else
                                ListePosteClient += Right("000" & iNb, 3) & ". " & iReader(0) & Environment.NewLine
                                iNb += 1
                            End If
                        End If
                    End While
                End Using
            End Using
        Catch ex As Exception
            MsgBox(ex.Message)
        End Try
    End Function

    Public Function NbClientActif(Optional ConnexStr As String = "Data Source=C:\LkyRess\ManA.sqlite;Version=3;") As Decimal
        Dim MyString As String
        MyString = "SELECT Count(SiteAffectation_Tbl.Client) "
        MyString += " FROM SiteAffectation_Tbl "
        MyString += " WHERE (((SiteAffectation_Tbl.[Actif])=Yes)) "
        NbClientActif = MayStatVal(MyString, ConnexStr)
    End Function
    Public Function NbAgentActif(Optional ConnexStr As String = "Data Source=C:\LkyRess\ManA.sqlite;Version=3;") As Decimal
        Dim MyString As String
        MyString = "select count(*) from agents where Actif=1 "
        NbAgentActif = MayStatVal(MyString, ConnexStr)
    End Function
    Public Function NbAgentInactif(Optional ConnexStr As String = "Data Source=C:\LkyRess\ManA.sqlite;Version=3;") As Decimal
        Dim MyString As String
        MyString = "select count(*) from agents where Actif=0 "
        NbAgentInactif = MayStatVal(MyString, ConnexStr)
    End Function
    Public Function NbAgentFemmeActif(Optional ConnexStr As String = "Data Source=C:\LkyRess\ManA.sqlite;Version=3;") As Decimal
        Dim MyString As String
        MyString = "SELECT Count(*) "
        MyString += " FROM agents "
        MyString += " WHERE (Actif=1) AND (Sexe LIKE 'f') "
        NbAgentFemmeActif = MayStatVal(MyString, ConnexStr)
    End Function
    Public Function NbContatEnCoursValid(Optional ConnexStr As String = "Data Source=C:\LkyRess\ManA.sqlite;Version=3;") As Decimal
        Dim MyString As String
        MyString = "select count(*) from contratstbl where FinContr>='" & Today.ToString("yyyy-MM-dd") & "' "
        NbContatEnCoursValid = MayStatVal(MyString, ConnexStr)
    End Function
    Public Function NbAffectationEnCoursValid(Optional ConnexStr As String = "Data Source=C:\LkyRess\ManA.sqlite;Version=3;") As Decimal
        Dim MyString As String
        MyString = "select count(*) from affectation where FinAffect>='" & Today.ToString("yyyy-MM-dd") & "' "
        NbAffectationEnCoursValid = MayStatVal(MyString, ConnexStr)
    End Function

    Public Function NbContatEnCoursNonValid(Optional ConnexStr As String = "Data Source=C:\LkyRess\ManA.sqlite;Version=3;") As Decimal
        Dim MyString As String
        MyString = "select count(*) from contratstbl where FinContr<'" & Today.ToString("yyyy-MM-dd") & "' "
        NbContatEnCoursNonValid = MayStatVal(MyString, ConnexStr)
    End Function

    Public Function NbContatEnCoursJusquenFinDuMoisValid(Optional ConnexStr As String = "Data Source=C:\LkyRess\ManA.sqlite;Version=3;") As Decimal
        Dim MyString As String
        MyString = "SELECT Count(*) "
        MyString += " FROM contratstbl  c"
        MyString += " WHERE (c.FinContr >=#" & Today.ToString("yyyy-MM-dd") & "# and c.FinContr <=#" & FinDuMois(Today).ToString("yyyy-MM-dd") & "#)"
        MsgBox(MyString)
        NbContatEnCoursJusquenFinDuMoisValid = MayStatVal(MyString, ConnexStr)
    End Function

    Public Function NbAgentAyantTravaillePeriode(Datedebut As Date, Datefin As Date, Optional ConnexStr As String = "Data Source=C:\LkyRess\ManA.sqlite;Version=3;") As Integer
        NbAgentAyantTravaillePeriode = 0
        Dim NbEt, NbSt, NbSm As Integer
        Try
            Dim icmdstr As String = "select count(*) from agents a where a.DateEntree<='" & Datefin.ToString("yyyy-MM-dd") & "' and a.DateEntree not like '' "
            Using connx As New SQLiteConnection(ResolveMainDatabaseConnectionString(ConnexStr, False))
                connx.Open()
                NbAgentAyantTravaillePeriode = 0
                Using mycmd As New SQLiteCommand(icmdstr, connx)
                    Try
                        NbEt = mycmd.ExecuteScalar()
                    Catch ex As Exception
                        MsgBox(ex.Message)
                        NbEt = 0
                    End Try

                End Using
            End Using
            icmdstr = "select count(*) from agents a where a.DateSortie<='" & Datefin.ToString("yyyy-MM-dd") & "' and a.DateSortie not like '' "
            Using connx As New SQLiteConnection(ResolveMainDatabaseConnectionString(ConnexStr, False))
                connx.Open()
                Using mycmd As New SQLiteCommand(icmdstr, connx)
                    Try
                        NbSt = mycmd.ExecuteScalar()
                    Catch ex As Exception
                        MsgBox(ex.Message)
                        NbSt = 0
                    End Try
                End Using
            End Using
            icmdstr = "select count(*) from agents a  where a.DateSortie <'" & Datefin.ToString("yyyy-MM-dd") & "' and a.DateSortie >='" & Datedebut.ToString("yyyy-MM-dd") & "'"
            'MsgBox(icmdstr)
            Using connx As New SQLiteConnection(ResolveMainDatabaseConnectionString(ConnexStr, False))
                connx.Open()
                Using mycmd As New SQLiteCommand(icmdstr, connx)
                    Try
                        NbSm = mycmd.ExecuteScalar()
                    Catch ex As Exception
                        'MsgBox(ex.Message)
                        NbSm = 0
                    End Try
                End Using
            End Using
            NbAgentAyantTravaillePeriode = NbEt - NbSt + NbSm
        Catch ex As Exception
            MsgBox(ex.Message)
        End Try


    End Function
    Public Function NbAgentEntreePeriode(Datedebut As Date, Datefin As Date, Optional ConnexStr As String = "Data Source=C:\LkyRess\ManA.sqlite;Version=3;") As Integer
        NbAgentEntreePeriode = 0
        Try
            Dim icmdstr As String = "select count(*) from agents a where a.DateEntree<='" & Datefin.ToString("yyyy-MM-dd") & "' and a.DateEntree >='" & Datedebut.ToString("yyyy-MM-dd") & "'"
            'MsgBox(icmdstr)
            Using connx As New SQLiteConnection(ResolveMainDatabaseConnectionString(ConnexStr, False))
                connx.Open()
                Using mycmd As New SQLiteCommand(icmdstr, connx)
                    Try
                        NbAgentEntreePeriode = mycmd.ExecuteScalar()
                    Catch ex As Exception
                        MsgBox(ex.Message)
                        NbAgentEntreePeriode = 0
                    End Try

                End Using
            End Using
        Catch ex As Exception
            MsgBox(ex.Message)
        End Try


    End Function
    Public Function NbAgentSortiePeriode(Datedebut As Date, Datefin As Date, Optional ConnexStr As String = "Data Source=C:\LkyRess\ManA.sqlite;Version=3;") As Integer
        NbAgentSortiePeriode = 0
        Try
            Dim icmdstr = "select count(*) from agents a  where a.DateSortie <='" & Datefin.ToString("yyyy-MM-dd") & "' and a.DateSortie >='" & Datedebut.ToString("yyyy-MM-dd") & "'"
            ' MsgBox(icmdstr)
            Using connx As New SQLiteConnection(ResolveMainDatabaseConnectionString(ConnexStr, False))
                connx.Open()
                Using mycmd As New SQLiteCommand(icmdstr, connx)
                    Try
                        NbAgentSortiePeriode += mycmd.ExecuteScalar()
                    Catch ex As Exception
                        MsgBox(ex.Message)
                        NbAgentSortiePeriode = 0
                    End Try
                End Using
            End Using
        Catch ex As Exception
            MsgBox(ex.Message)
        End Try


    End Function

    Public Function FilmyCbx(MyCommandString As String, MyCbx As ComboBox, Optional MyConxStr As String = "Data Source=C:\LkyRess\ManA.sqlite;Version=3;") As Boolean
        FilmyCbx = False
        Try
            Using iconn As New SQLiteConnection(ResolveMainDatabaseConnectionString(MyConxStr, False))
                iconn.Open()
                Using icmd As New SQLiteCommand(MyCommandString, iconn)
                    Dim iReader As SQLiteDataReader = icmd.ExecuteReader
                    MyCbx.Items.Clear()
                    While iReader.Read
                        If Not IsDBNull(iReader(0)) Then
                            MyCbx.Items.Add(iReader(0))
                        End If
                    End While
                    FilmyCbx = True
                End Using

            End Using

        Catch ex As Exception
            MsgBox(ex.Message)
            FilmyCbx = False
        End Try
    End Function
    Public Function FilmyLbx(MyCommandString As String, MyCbx As ListBox, Optional MyConxStr As String = "Data Source=C:\LkyRess\ManA.sqlite;Version=3;") As Boolean
        FilmyLbx = False
        Try
            Using iconn As New SQLiteConnection(ResolveMainDatabaseConnectionString(MyConxStr, False))
                iconn.Open()
                Using icmd As New SQLiteCommand(MyCommandString, iconn)
                    Dim iReader As SQLiteDataReader = icmd.ExecuteReader
                    MyCbx.Items.Clear()
                    While iReader.Read
                        If Not IsDBNull(iReader(0)) Then
                            MyCbx.Items.Add(iReader(0))
                        End If
                    End While
                    FilmyLbx = True
                End Using

            End Using

        Catch ex As Exception
            MsgBox(ex.Message)
            FilmyLbx = False
        End Try
    End Function
    Public Function ComptTypeContrat(icmdst As String, Optional MyConxStr As String = "Data Source=C:\LkyRess\ManA.sqlite;Version=3;") As String
        ComptTypeContrat = ""
        'MyConxStr = "select n.IdNature, count(IdContr) from contratstbl c join contratsnature n on c.NaturContr=n.NatureContr group by n.IdNature"
        If File.Exists(Path.Combine(UserPath, "ManA.sqlite")) Then MyConxStr = $"Data Source={Path.Combine(UserPath, "ManA.sqlite")};Version=3;"
        Dim mytext As String = ""
        MsgBox(icmdst)
        Try
            Using iconn As New SQLiteConnection(ResolveMainDatabaseConnectionString(MyConxStr, False))
                iconn.Open()
                Using icmd As New SQLiteCommand(icmdst, iconn)
                    Dim iReader As SQLiteDataReader = icmd.ExecuteReader
                    'MyCbx.Items.Clear()
                    While iReader.Read
                        If Not IsDBNull(iReader(0)) Then
                            mytext += iReader(0)
                            MsgBox(mytext)
                        End If
                    End While
                    ComptTypeContrat = mytext
                    'FilmyCbx() = True
                End Using

            End Using

        Catch ex As Exception
            MsgBox(ex.Message)
        End Try

    End Function
    Public Function MyContratList(MyCommandString As String, Optional MyConxStr As String = "Data Source=C:\LkyRess\ManA.sqlite;Version=3;") As String
        MyContratList = "| "
        If File.Exists(Path.Combine(UserPath, "ManA.sqlite")) Then MyConxStr = $"Data Source={Path.Combine(UserPath, "ManA.sqlite")};Version=3;"
        Try
            Using iconn As New SQLiteConnection(ResolveMainDatabaseConnectionString(MyConxStr, False))
                iconn.Open()
                Using icmd As New SQLiteCommand(MyCommandString, iconn)
                    Dim iReader As SQLiteDataReader = icmd.ExecuteReader
                    While iReader.Read
                        If Not IsDBNull(iReader(0)) AndAlso Not IsDBNull(iReader(1)) Then
                            MyContratList += iReader(0) & " : " & iReader(1) & " | " 'Environment.NewLine
                        End If
                    End While
                End Using

            End Using

        Catch ex As Exception
            MsgBox(ex.Message)
        End Try

    End Function
    Public Function MyAffectationVilleList(MyCommandString As String, Optional MyConxStr As String = "Data Source=C:\LkyRess\ManA.sqlite;Version=3;") As String
        MyAffectationVilleList = "| "
        If File.Exists(Path.Combine(UserPath, "ManA.sqlite")) Then MyConxStr = $"Data Source={Path.Combine(UserPath, "ManA.sqlite")};Version=3;"
        Try
            Using iconn As New SQLiteConnection(ResolveMainDatabaseConnectionString(MyConxStr, False))
                iconn.Open()
                Using icmd As New SQLiteCommand(MyCommandString, iconn)
                    Dim iReader As SQLiteDataReader = icmd.ExecuteReader
                    While iReader.Read
                        If Not IsDBNull(iReader(0)) AndAlso Not IsDBNull(iReader(1)) Then
                            MyAffectationVilleList += iReader(0) & " : " & iReader(1) & " | " 'Environment.NewLine
                        End If
                    End While
                End Using

            End Using

        Catch ex As Exception
            MsgBox(ex.Message)
        End Try

    End Function

    Public Function DeleteData(iCommandString As String, Optional iConnectStr As String = "Data Source=C:\LkyRess\ManA.sqlite;Version=3;") As Boolean
        DeleteData = False
        If Not CanExecuteDatabaseMutationInCurrentMode(iCommandString, iConnectStr) Then Return False
        Dim myw As New WaitFrm
        myw.Show()
        Try
            Dim writeConnectionString As String = ResolveMainDatabaseConnectionString(iConnectStr, True)
            Using iconnx As New SQLiteConnection(writeConnectionString)
                iconnx.Open()
                Using icmd As New SQLiteCommand(iCommandString, iconnx)
                    icmd.ExecuteNonQuery()
                    DeleteData = True
                End Using
            End Using
            If DeleteData AndAlso Not LocalModeBb AndAlso
               IsMainDatabasePath(New SQLiteConnectionStringBuilder(writeConnectionString).DataSource) Then
                NotifyGeneralDatabaseChanged()
            End If
        Catch ex As Exception
            MsgBox(ex.Message)
            DeleteData = False
        End Try
        myw.Close()
    End Function
    Public Function ListeAgentFinContrat(Optional iConxStr As String = "Data Source=C:\LkyRess\ManA.sqlite;Version=3;") As String
        ListeAgentFinContrat = "=== CONTRATS A ECHEANCE ==="
        Dim istr As String = "select a.NomPrenoms||' => '|| n.IdNature ||' (' ||strftime('%d-%m-%Y', c.DebutContr)|| ' - '||strftime('%d-%m-%Y',c.FinContr)||')' as [Liste des Agents] "
        istr += " from ((contratstbl c join agents a on c.NomPrenoms=a.NumMatr) join contratsnature n on n.NatureContr=c.NaturContr) join affectation af on af.AgentAffect=a.NomPrenoms  " ' FinContr=#" & MaxDateFinContrat.ToString("MM/dd/yyyy") & "#  "
        istr += " where a.Actif=1 and c.FinContr>=date() and c.FinContr<=date('now','+1 month','-1 day') and af.FinAffect>=date() order by a.NomPrenoms "
        Dim iWord As String = ""
        Try
            Using Iconnx As New SQLiteConnection(ResolveMainDatabaseConnectionString(iConxStr, False))
                Iconnx.Open()
                Using iCmd As New SQLiteCommand(istr, Iconnx)
                    Dim iReader As SQLiteDataReader = iCmd.ExecuteReader
                    Dim iNb As Integer = 1
                    Do While iReader.Read
                        iWord += Right("000" & iNb, 3) & ". " & iReader(0) & Environment.NewLine
                        iNb += 1
                    Loop
                End Using
            End Using
            If iWord.Length > 0 Then
                Dim iLength As Integer = iWord.Length - 2
                If iLength > 0 Then iWord = Left(iWord, iLength)
            End If
        Catch ex As Exception
            MsgBox("code Error 200:" & ex.Message)
            iWord = ""
        End Try
        If iWord <> "" Then
            ListeAgentFinContrat += Environment.NewLine & iWord
        Else
            ListeAgentFinContrat = ""
        End If
    End Function
    Public Function ListePosteActuel(Optional iConxStr As String = "Data Source=C:\LkyRess\ManA.sqlite;Version=3;") As String
        ListePosteActuel = ""
        Dim istr As String = "select a.Fonction, count(*) from agents a join fonction f on a.Fonction=f.Fonction where a.Actif=1 group by a.Fonction order by f.Niveau,f.Fonction "
        Dim iWord As String = ""
        Try
            Using Iconnx As New SQLiteConnection(ResolveMainDatabaseConnectionString(iConxStr, False))
                Iconnx.Open()
                Using iCmd As New SQLiteCommand(istr, Iconnx)
                    Dim iReader As SQLiteDataReader = iCmd.ExecuteReader
                    Dim iNb As Integer = 1
                    Do While iReader.Read
                        iWord += iNb & ". " & iReader(0) & " : " & iReader(1) & Environment.NewLine
                        iNb += 1
                    Loop
                End Using
            End Using
            If iWord.Length > 0 Then
                Dim iLength As Integer = iWord.Length - 2
                If iLength > 0 Then iWord = Left(iWord, iLength)
            End If
        Catch ex As Exception
            MsgBox("code Error 200:" & ex.Message)
            iWord = ""
        End Try
        If iWord <> "" Then
            ListePosteActuel += Environment.NewLine & iWord
        Else
            ListePosteActuel = ""
        End If
    End Function
    Public Function ListeAgentSortisActif(Optional iConxStr As String = "Data Source=C:\LkyRess\ManA.sqlite;Version=3;") As String
        ListeAgentSortisActif = "=== AGENT ACTIF MAIS AYANT UNE DATE DE SORTIE ==="
        Dim istr As String = "select a.NomPrenoms||' => '|| a.DateSortie as [Liste des Agents] "
        istr += " from agents a  " ' FinContr=#" & MaxDateFinContrat.ToString("MM/dd/yyyy") & "#  "
        istr += " where a.actif =1 and ( a.DateSortie not null or a.DateSortie not like '' ) order by a.NomPrenoms "
        Dim iWord As String = ""
        Try
            Using Iconnx As New SQLiteConnection(ResolveMainDatabaseConnectionString(iConxStr, False))
                Iconnx.Open()
                Using iCmd As New SQLiteCommand(istr, Iconnx)
                    Dim iReader As SQLiteDataReader = iCmd.ExecuteReader
                    Dim iNb As Integer = 1
                    Do While iReader.Read
                        iWord += Right("000" & iNb, 3) & ". " & iReader(0) & Environment.NewLine
                        iNb += 1
                    Loop
                End Using
            End Using
            If iWord.Length > 0 Then
                Dim iLength As Integer = iWord.Length - 2
                If iLength > 0 Then iWord = Left(iWord, iLength)
            End If
        Catch ex As Exception
            MsgBox("code Error 200:" & ex.Message)
            iWord = ""
        End Try
        If iWord <> "" Then
            ListeAgentSortisActif += Environment.NewLine & iWord
        Else
            ListeAgentSortisActif = ""
        End If
    End Function
    Public Function ListeAgentInActifSansDateSortie(Optional iConxStr As String = "Data Source=C:\LkyRess\ManA.sqlite;Version=3;") As String
        ListeAgentInActifSansDateSortie = "=== AGENT INACTIF SANS DATE DE SORTIE ==="
        Dim istr As String = "select a.NomPrenoms as [Liste des Agents] "
        istr += " from agents a  " ' FinContr=#" & MaxDateFinContrat.ToString("MM/dd/yyyy") & "#  "
        istr += " where a.actif =0 and ( a.DateSortie is null or a.DateSortie like '' ) order by a.NomPrenoms "
        Dim iWord As String = ""
        Try
            Using Iconnx As New SQLiteConnection(ResolveMainDatabaseConnectionString(iConxStr, False))
                Iconnx.Open()
                Using iCmd As New SQLiteCommand(istr, Iconnx)
                    Dim iReader As SQLiteDataReader = iCmd.ExecuteReader
                    Dim iNb As Integer = 1
                    Do While iReader.Read
                        iWord += Right("000" & iNb, 3) & ". " & iReader(0) & Environment.NewLine
                        iNb += 1
                    Loop
                End Using
            End Using
            If iWord.Length > 0 Then
                Dim iLength As Integer = iWord.Length - 2
                If iLength > 0 Then iWord = Left(iWord, iLength)
            End If
        Catch ex As Exception
            MsgBox("code Error 200:" & ex.Message)
            iWord = ""
        End Try
        If iWord <> "" Then
            ListeAgentInActifSansDateSortie += Environment.NewLine & iWord
        Else
            ListeAgentInActifSansDateSortie = ""
        End If
    End Function

    Public Function StatAgent(Optional iConxStr As String = "Data Source=C:\LkyRess\ManA.sqlite;Version=3;") As String
        StatAgent = ""
        Dim iText As String = ""
        iText = MyStatValStr("SELECT count (*) from agents a where a.Actif=1", iConxStr)
        If iText <> "" Then StatAgent &= "Agents actifs : " & iText
        iText = MyStatValStr("SELECT count (*) from contratstbl c where c.FinContr>=date()", iConxStr)
        If iText <> "" Then StatAgent &= Environment.NewLine & "Contrats : " & iText
        iText = MyStatValStr("SELECT count (*) from affectation a where a.FinAffect>=date()", iConxStr)
        If iText <> "" Then StatAgent &= Environment.NewLine & "Affectations : " & iText
        iText = MyStatValStr("select count(*) from agents a where (a.Actif=0 and a.DateSortie>=date('now','start of month'))", iConxStr)
        If iText <> "" Then StatAgent &= Environment.NewLine & "Sortis ce mois : " & iText
        iText = MyStatValStr("select count(*) from agents a where (a.Actif=0 and a.DateSortie>=date('now','start of month')) or a.Actif=1", iConxStr)
        If iText <> "" Then StatAgent &= Environment.NewLine & "Agents à payer : " & iText
        Dim Tagent As Integer = MyStatValStr("SELECT count (*) from agents a where a.Actif=1", iConxStr)
        Dim TFagent As Integer = MyStatValStr("SELECT count (*) from agents a where a.Actif=1 and Sexe like 'f%'", iConxStr)
        Dim TMagent As Integer = MyStatValStr("SELECT count (*) from agents a where a.Actif=1 and Sexe like 'm%'", iConxStr)
        If Tagent > 0 Then
            If StatAgent <> "" Then StatAgent &= Environment.NewLine & "----"
            'iText = (MyStatValStr("SELECT count (*) from agents a where a.Actif=1 and Sexe like 'f%'", iConxStr) * 100 / Tagent)
            StatAgent &= Environment.NewLine & "F : " & TFagent & " (" & Math.Round(TFagent * 100 / Tagent, 0) & "%)"
            StatAgent &= Environment.NewLine & "M : " & TMagent & " (" & Math.Round(TMagent * 100 / Tagent, 0) & "%)"
        End If
        If StatAgent <> "" Then StatAgent &= Environment.NewLine & "----"
        StatAgent &= ListePosteActuel(iConxStr)
        If StatAgent <> "" Then StatAgent &= Environment.NewLine & "----"
        iText = MyStatValStr("SELECT min( cast ((julianday('now') -julianday(a.DateNaiss))/365.25 as integer) ) from agents a where a.Actif=1", iConxStr)
        If iText <> "" Then StatAgent &= Environment.NewLine & "Age Min : " & iText
        iText = MyStatValStr("SELECT cast ( avg( cast ((julianday('now') -julianday(a.DateNaiss))/365.25 as integer) ) as integer) from agents a where a.Actif=1", iConxStr)
        If iText <> "" Then StatAgent &= Environment.NewLine & "Age Moy : " & iText
        iText = MyStatValStr("SELECT Max( cast ((julianday('now') -julianday(a.DateNaiss))/365.25 as integer) ) from agents a where a.Actif=1", iConxStr)
        If iText <> "" Then StatAgent &= Environment.NewLine & "Age Max : " & iText

    End Function
    Public Function StatClient(Optional iConxStr As String = "Data Source=C:\LkyRess\ManA.sqlite;Version=3;") As String
        StatClient = ""
        Dim iText As String = ""
        iText = MyStatValStr("SELECT count (*) from client c where c.Actif=1", iConxStr)
        If iText <> "" Then StatClient &= "Clients actifs : " & iText
        iText = MyStatValStr("SELECT count (*) from siteaffectation c where c.Actif=1", iConxStr)
        If iText <> "" Then StatClient &= Environment.NewLine & "Site actifs : " & iText
        iText = MyStatValStr("select count(*) from  (SELECT count (*) from siteaffectation c join affectation a on c.NomSite=a.SiteAffect where c.Actif=1 and a.FinAffect>=date() group by c.Localisation)", iConxStr)
        If iText <> "" Then StatClient &= Environment.NewLine & "Nb de ville : " & iText

    End Function
    Public Function ListeAgentFinAffectation(Optional DureeLimite As Integer = 15, Optional iConxStr As String = "Data Source=C:\LkyRess\ManA.sqlite;Version=3;") As String
        ListeAgentFinAffectation = "=== AFFECTATION A ECHEANCE ==="
        Dim istr As String = "select c.AgentAffect||' => (' ||strftime('%d/%m/%Y', c.DateAffect)|| ' - '||strftime('%d/%m/%Y',c.FinAffect)||')' as [Liste des Agents] "
        istr += " from AFFECTATION c  "
        istr += " where cast(-julianday('now') +julianday(c.FinAffect)+1 as integer) <" & DureeLimite
        istr += " and c.FinAffect>=date() "
        'istr += " GROUP BY NomPrenom "
        Dim iWord As String = ""
        Try
            Using Iconnx As New SQLiteConnection(ResolveMainDatabaseConnectionString(iConxStr, False))
                Iconnx.Open()
                Using iCmd As New SQLiteCommand(istr, Iconnx)
                    Dim iReader As SQLiteDataReader = iCmd.ExecuteReader
                    Dim iNb As Integer = 1
                    Do While iReader.Read
                        iWord += Right("000" & iNb, 3) & ". " & iReader(0) & Environment.NewLine
                        iNb += 1
                    Loop
                End Using
            End Using
            If iWord.Length > 0 Then
                Dim iLength As Integer = iWord.Length - 2
                If iLength > 0 Then iWord = Left(iWord, iLength)
            End If
        Catch ex As Exception
            MsgBox("code Error 200:" & ex.Message)
            iWord = ""
        End Try
        If iWord <> "" Then
            ListeAgentFinAffectation += Environment.NewLine & iWord
        Else
            ListeAgentFinAffectation = ""
        End If
    End Function


    Public Function RappelActifs(Optional iConxStr As String = "Data Source=C:\LkyRess\ManA.sqlite;Version=3;") As String
        RappelActifs = "=== MEMOS ==="
        Dim istr As String = "Select r.NoteRappel from rappels r "
        istr += " where r.Actif=1 and r.Debut<=date()  "
        Dim iWord As String = ""
        Try
            Using Iconnx As New SQLiteConnection(ResolveMainDatabaseConnectionString(iConxStr, False))
                Iconnx.Open()
                Using iCmd As New SQLiteCommand(istr, Iconnx)
                    Dim iReader As SQLiteDataReader = iCmd.ExecuteReader
                    Dim iNb As Integer = 1
                    Do While iReader.Read
                        If iReader(0) <> "" Then
                            iWord += Right("000" & iNb, 3) & ". " & iReader(0) & Environment.NewLine
                            iNb += 1
                        End If
                    Loop
                End Using
            End Using
            If iWord.Length > 0 Then
                Dim iLength As Integer = iWord.Length - 2
                If iLength > 0 Then iWord = Left(iWord, iLength)
            End If
        Catch ex As Exception
            MsgBox("code Error 300:" & ex.Message)
            iWord = ""
        End Try
        If iWord <> "" Then
            RappelActifs += Environment.NewLine & iWord
        Else
            RappelActifs = ""
        End If
    End Function
    Public Function ResumeAgentActif(NomAgent As String) As String
        Dim iText As String = ""
        Dim iStr As String = "select a.NomPrenoms,a.Contacts,af.SiteAffect,n.IdNature,c.FinContr,a.Sexe,a.Fonction, cast((julianday('now')-julianday(a.DateNaiss))/365.25 as integer) as age, cast((julianday('now')-julianday(c.DebutContr))/30.44 as integer) as anciennete, "
        iStr += " a.DateEntree,a.VilleResidence,a.Quartier "
        iStr += " from ((agents a join contratstbl c on a.NumMatr=c.NomPrenoms) join affectation af on af.AgentAffect=a.NomPrenoms) join contratsnature n on n.NatureContr=c.NaturContr   "
        iStr += " where a.Actif and c.FinContr>= date() and af.FinAffect>date() "
        iStr += " and a.NomPrenoms='" & Apost(NomAgent) & "' "
        If File.Exists(Path.Combine(UserPath, "ManA.sqlite")) Then iConnectStr = $"Data Source={Path.Combine(UserPath, "ManA.sqlite")};Version=3;"
        Try

            Using iconnx As New SQLiteConnection(ResolveMainDatabaseConnectionString(iConnectStr, False))
                iconnx.Open()
                Using iCmd As New SQLiteCommand(iStr, iconnx)
                    Dim iReader As SQLiteDataReader = iCmd.ExecuteReader
                    While iReader.Read
                        iText += "Contacts : " & iReader(1) & Environment.NewLine
                        iText += "Site actuel : " & iReader(2) & Environment.NewLine
                        iText += iReader(3) & " a fin " & iReader(4) & Environment.NewLine
                        iText += "Sexe : " & iReader(5) & " / Fonction : " & iReader(6) & Environment.NewLine
                        iText += "Age : " & iReader(7) & " / Ancienneté : " & iReader(8) & " mois" & Environment.NewLine
                        iText += "Date d'entrée : " & iReader(9) & Environment.NewLine
                        iText += "Ville : " & iReader(10) & " / Quartier : " & iReader(11) & Environment.NewLine
                        'iText += iReader(0) & " (" & iReader(2) & " - " & iReader(1) & ")" & Environment.NewLine
                    End While
                End Using
            End Using
        Catch ex As Exception
            MsgBox(ex.Message)
        End Try

        If iText.Length >= 2 Then
            Dim iLengh As Integer = iText.Length - 2
            iText = Left(iText, iLengh)
        End If
        ResumeAgentActif = iText
        'MsgBox(ResumeAgentActif, MsgBoxStyle.OkOnly, UCase(NomAgent))
    End Function
    Public Function ResumeAffect(NomAgent As String) As String
        ResumeAffect = "" 'UCase(NomAgent) & Environment.NewLine
        Dim iCount As Integer = 0
        Dim iCount2 As Integer = 0
        Dim iStr As String = "select SiteAffect, FinAffect,DateAffect from affectation  where "
        iStr += " AgentAffect='" & Apost(NomAgent) & "'  order by DateAffect desc"
        If File.Exists(Path.Combine(UserPath, "ManA.sqlite")) Then iConnectStr = $"Data Source={Path.Combine(UserPath, "ManA.sqlite")};Version=3;"

        Using iconnx As New SQLiteConnection(ResolveMainDatabaseConnectionString(iConnectStr, False))
            iconnx.Open()
            Using iCmd As New SQLiteCommand(iStr, iconnx)
                Dim iReader As SQLiteDataReader = iCmd.ExecuteReader
                While iReader.Read
                    iCount += 1
                    If Not IsDBNull(iReader(0)) AndAlso Not IsDBNull(iReader(1)) AndAlso Not IsDBNull(iReader(2)) Then
                        If iCount <= 30 Then
                            ResumeAffect += iCount & ". " & iReader(0) & " (" & iReader(2) & " - " & iReader(1) & ")" & Environment.NewLine
                        Else
                            iCount2 += 1
                        End If
                    End If

                End While
                If iCount2 > 0 Then ResumeAffect += "... + " & iCount2 & " autre(s) élement(s)"
            End Using

        End Using
    End Function
    Public Function ResumeCtr(NomAgent As String) As String
        ResumeCtr = "" ' UCase(NomAgent) & Environment.NewLine
        Dim iCount As Integer = 0
        Dim iCount2 As Integer = 0
        Dim iStr As String = "SELECT natc.IdNature as Type,crt.DebutContr , crt.FinContr  "
        iStr += " FROM CONTRATSTBL crt join agents ag on ag.NumMatr=crt.NomPrenoms join contratsnature natc on crt.NaturContr=natc.NatureContr " '& Apost(NomAgent) & "'  order by DateAffect desc"
        iStr += " where ag.NomPrenoms='" & Apost(NomAgent) & "'  order by crt.DebutContr desc"
        If File.Exists(Path.Combine(UserPath, "ManA.sqlite")) Then iConnectStr = $"Data Source={Path.Combine(UserPath, "ManA.sqlite")};Version=3;"

        Using iconnx As New SQLiteConnection(ResolveMainDatabaseConnectionString(iConnectStr, False))
            iconnx.Open()
            Using iCmd As New SQLiteCommand(iStr, iconnx)
                Dim iReader As SQLiteDataReader = iCmd.ExecuteReader
                While iReader.Read
                    iCount += 1
                    If Not IsDBNull(iReader(0)) AndAlso Not IsDBNull(iReader(1)) AndAlso Not IsDBNull(iReader(2)) Then
                        If iCount <= 30 Then
                            ResumeCtr += iCount & ". " & iReader(0) & " (" & iReader(1) & " - " & iReader(2) & ")" & Environment.NewLine
                        Else
                            iCount2 += 1
                        End If
                    End If

                End While
                If iCount2 > 0 Then ResumeCtr += "... + " & iCount2 & " autre(s) élement(s)"
            End Using

        End Using
    End Function
    Public Function ResumeAbs(NomAgent As String) As String
        ResumeAbs = "" 'UCase(NomAgent) & Environment.NewLine
        Dim iCount As Integer = 0
        Dim iCount2 As Integer = 0
        Dim iStr As String = "select DateDebut, DateFin, Motif from Absences where "
        iStr += " NomPrenom='" & Apost(NomAgent) & "'  order by DateDebut desc"

        If File.Exists(Path.Combine(UserPath, "ManA.sqlite")) Then iConnectStr = $"Data Source={Path.Combine(UserPath, "ManA.sqlite")};Version=3;"
        Using iconnx As New SQLiteConnection(ResolveMainDatabaseConnectionString(iConnectStr, False))
            iconnx.Open()
            Using iCmd As New SQLiteCommand(iStr, iconnx)
                Dim iReader As SQLiteDataReader = iCmd.ExecuteReader
                While iReader.Read
                    iCount += 1
                    If Not IsDBNull(iReader(0)) AndAlso Not IsDBNull(iReader(1)) AndAlso Not IsDBNull(iReader(2)) Then
                        If iCount <= 30 Then
                            ResumeAbs += iCount & ". " & iReader(2) & " (" & iReader(0) & " - " & iReader(1) & ")" & Environment.NewLine
                        Else
                            iCount2 += 1
                        End If
                    End If

                End While
                If iCount2 > 0 Then ResumeAbs += "... + " & iCount2 & " autre(s) élement(s)"
            End Using

        End Using
    End Function
    Public Function ResumeHS(NomAgent As String) As String
        ResumeHS = "" 'UCase(NomAgent) & Environment.NewLine
        Dim iCount As Integer = 0
        Dim iCount2 As Integer = 0
        Dim iStr As String = "select DateHS, NbFaction, Obs from heuresup where "
        iStr += " Agent='" & Apost(NomAgent) & "'  order by DateHS desc"

        If File.Exists(Path.Combine(UserPath, "ManA.sqlite")) Then iConnectStr = $"Data Source={Path.Combine(UserPath, "ManA.sqlite")};Version=3;"
        Using iconnx As New SQLiteConnection(ResolveMainDatabaseConnectionString(iConnectStr, False))
            iconnx.Open()
            Using iCmd As New SQLiteCommand(iStr, iconnx)
                Dim iReader As SQLiteDataReader = iCmd.ExecuteReader
                While iReader.Read
                    iCount += 1
                    If Not IsDBNull(iReader(0)) AndAlso Not IsDBNull(iReader(1)) AndAlso Not IsDBNull(iReader(2)) Then
                        If iCount <= 30 Then
                            ResumeHS += iCount & ". " & iReader(0) & " | " & iReader(2) & " | " & iReader(1) & "" & Environment.NewLine
                        Else
                            iCount2 += 1
                        End If
                    End If

                End While
                If iCount2 > 0 Then ResumeHS += "... + " & iCount2 & " autre(s) élement(s)"
            End Using

        End Using
    End Function

    Public Function ResumePlanning(NomAgent As String, debut As Date, fin As Date) As String
        ResumePlanning = "" 'UCase(NomAgent) & Environment.NewLine
        Try
            Dim iCount As Integer = 0
            Dim iCount2 As Integer = 0
            Dim iStr As String = "select case strftime('%u', p.DatePlan) when '1' then 'Lun.'  when '2' then 'Mar.'  when '3' then 'Mer.'  when '4' then 'Jeu.'  when '5' then 'Ven.'  when '6' then 'Sam.'  when '7' then 'Dim.'   end  "
            iStr += "  ||' '||strftime('%d/%m', p.DatePlan) as Jour , "
            iStr += " po.Designation from planposte p join postes po on p.Poste=po.Code "
            iStr += " where p.DatePlan>='" & debut.ToString("yyyy-MM-dd") & "' and p.DatePlan<='" & fin.ToString("yyyy-MM-dd") & "'"
            iStr += "  and (p.Agent like '%" & Apost(NomAgent) & "%' or po.Designation like '%" & Apost(NomAgent) & "%') "
            iStr += " order by p.DatePlan, p.Agent,po.Designation"
            'iStr += " "
            'iStr += " "
            'iStr += " Agent='" & Apost(NomAgent) & "'  order by DateHS desc"

            If File.Exists(Path.Combine(UserPath, "ManA.sqlite")) Then iConnectStr = $"Data Source={Path.Combine(UserPath, "ManA.sqlite")};Version=3;"
            Using iconnx As New SQLiteConnection(ResolveMainDatabaseConnectionString(iConnectStr, False))
                iconnx.Open()
                Using iCmd As New SQLiteCommand(iStr, iconnx)
                    Dim iReader As SQLiteDataReader = iCmd.ExecuteReader
                    While iReader.Read
                        iCount += 1
                        If Not IsDBNull(iReader(0)) AndAlso Not IsDBNull(iReader(1)) Then
                            If iCount <= 30 Then
                                ResumePlanning += iCount & ". " & iReader(0) & " >> " & iReader(1) & "" & Environment.NewLine
                            Else
                                iCount2 += 1
                            End If
                        End If

                    End While
                    If iCount2 > 0 Then ResumePlanning += "... + " & iCount2 & " autre(s) élement(s)"
                End Using

            End Using

        Catch ex As Exception
            MsgBox(ex.Message)
        End Try

    End Function
    Public Function ResumePlanningPoste(NomPoste As String, debut As Date, fin As Date) As String
        ResumePlanningPoste = "" 'UCase(NomAgent) & Environment.NewLine
        Try
            Dim iCount As Integer = 0
            Dim iCount2 As Integer = 0
            Dim iStr As String = "select case strftime('%u', p.DatePlan) when '1' then 'Lun.'  when '2' then 'Mar.'  when '3' then 'Mer.'  when '4' then 'Jeu.'  when '5' then 'Ven.'  when '6' then 'Sam.'  when '7' then 'Dim.'   end  "
            iStr += "  ||' '||strftime('%d/%m', p.DatePlan) as Jour , "
            iStr += " p.Agent from planposte p join postes po on p.Poste=po.Code "
            iStr += " where p.DatePlan>='" & debut.ToString("yyyy-MM-dd") & "' and p.DatePlan<='" & fin.ToString("yyyy-MM-dd") & "'"
            iStr += " and (po.Designation like '%" & Apost(NomPoste) & "%') " 'or po.Designation like '%" & Apost(NomAgent) & "%') "
            iStr += " order by p.DatePlan, p.Agent,po.Designation"
            'iStr += " "
            'iStr += " "
            'iStr += " Agent='" & Apost(NomAgent) & "'  order by DateHS desc"

            If File.Exists(Path.Combine(UserPath, "ManA.sqlite")) Then iConnectStr = $"Data Source={Path.Combine(UserPath, "ManA.sqlite")};Version=3;"
            Using iconnx As New SQLiteConnection(ResolveMainDatabaseConnectionString(iConnectStr, False))
                iconnx.Open()
                Using iCmd As New SQLiteCommand(iStr, iconnx)
                    Dim iReader As SQLiteDataReader = iCmd.ExecuteReader
                    While iReader.Read
                        iCount += 1
                        If Not IsDBNull(iReader(0)) AndAlso Not IsDBNull(iReader(1)) Then
                            If iCount <= 30 Then
                                ResumePlanningPoste += iCount & ". " & iReader(0) & " >> " & iReader(1) & "" & Environment.NewLine
                            Else
                                iCount2 += 1
                            End If
                        End If

                    End While
                    If iCount2 > 0 Then ResumePlanningPoste += "... + " & iCount2 & " autre(s) élement(s)"
                End Using

            End Using

        Catch ex As Exception
            MsgBox(ex.Message)
        End Try

    End Function

    Public Function ResumeClient(iName As String, Optional iConxStr As String = "Data Source=C:\LkyRess\ManA.sqlite;Version=3;") As String
        Dim iResum As String = "" 'UCase(iName) & Environment.NewLine
        iResum += "=== Montant facturation : " & Format(MayStatVal("select c.MontantFacturationUnitaire from client c where c.NomClient like '" & Apost(iName) & "'", iConxStr), "# ###") & Environment.NewLine
        iResum += "=== Date Début : " & MyStatValStr("select c.DateDebutCollabor from client c where c.NomClient like '" & Apost(iName) & "'", iConxStr) & Environment.NewLine
        iResum += "=== Date fin : " & MyStatValStr("select c.DateFinCollabor from client c where c.NomClient like '" & Apost(iName) & "'", iConxStr) & Environment.NewLine
        iResum += "=== Total d'agents : " & MyStatValStr("select count(*) as NbAgent from siteaffectation s  join affectation a on a.SiteAffect=s.NomSite where  s.Actif=1 and a.FinAffect>=date() and  s.Client not like '%g2s%' and s.Client='" & Apost(iName) & "'", iConxStr) & Environment.NewLine
        iResum += "=== Site ====" & Environment.NewLine & ListeSiteClient(iName, iConxStr)
        ResumeClient = iResum
    End Function
    Public Function ListeAgentClient(iName As String, Optional iConxStr As String = "Data Source=C:\LkyRess\ManA.sqlite;Version=3;") As String
        ListeAgentClient = ""
        Dim istr As String = "select a.AgentAffect||' ('|| a.SiteAffect ||')' as NbAgent from siteaffectation s  join affectation a on a.SiteAffect=s.NomSite "
        'istr += " from ((contratstbl c join agents a on c.NomPrenoms=a.NumMatr) join contratsnature n on n.NatureContr=c.NaturContr) join affectation af on af.AgentAffect=a.NomPrenoms  " ' FinContr=#" & MaxDateFinContrat.ToString("MM/dd/yyyy") & "#  "
        istr += " where  s.Actif=1 and a.FinAffect>=date() and s.Client='" & Apost(iName) & "'  order by a.AgentAffect"
        'istr += " AND NomPrenom Like '" & Apost(NomAgent) & "' "
        'istr += " GROUP BY NomPrenom "
        Dim iWord As String = ""
        Try
            Using Iconnx As New SQLiteConnection(ResolveMainDatabaseConnectionString(iConxStr, False))
                Iconnx.Open()
                Using iCmd As New SQLiteCommand(istr, Iconnx)
                    Dim iReader As SQLiteDataReader = iCmd.ExecuteReader
                    Dim iNb As Integer = 1
                    Do While iReader.Read
                        iWord += Right("000" & iNb, 3) & ". " & iReader(0) & Environment.NewLine
                        iNb += 1
                    Loop
                End Using
            End Using
            If iWord.Length > 0 Then
                Dim iLength As Integer = iWord.Length - 2
                If iLength > 0 Then iWord = Left(iWord, iLength)
            End If
        Catch ex As Exception
            MsgBox("code Error 200:" & ex.Message)
            iWord = ""
        End Try
        If iWord <> "" Then
            ListeAgentClient += Environment.NewLine & iWord
        Else
            ListeAgentClient = ""
        End If
    End Function
    Public Function ListePermissionCongeEnAttente(Optional TypeConge As String = "%", Optional iConxStr As String = "Data Source=C:\LkyRess\ManA.sqlite;Version=3;") As String
        ListePermissionCongeEnAttente = ""
        Dim istr As String = "SELECT A.NomPrenom||' ('||strftime('%d/%m/%Y',A.DebutDmd)||' - '||strftime('%d/%m/%Y',A.FinDmd)||') > Durée : '|| CAST (JULIANDAY(A.FinDmd)-JULIANDAY (A.DebutDmd)+1 AS INTEGER) AS DELAI "
        istr += " from ABSENCES A "
        istr += " WHERE A.StdBy=1 AND  CAST (JULIANDAY(A.DebutDmd)-JULIANDAY ('now') AS INTEGER)<15 "
        istr += " AND A.Motif LIKE '%" & Apost(TypeConge) & "%' "
        If LCase(TypeConge).Contains("permis") Then
            istr += " ORDER BY A.DebutDmd,A.NomPrenom"
        ElseIf LCase(TypeConge).Contains("cong") Then
            istr += " ORDER BY A.DateDmd,A.NomPrenom  "
        Else
            istr += " ORDER BY A.NomPrenom  "
        End If
        Dim iWord As String = ""
        Try
            Using Iconnx As New SQLiteConnection(ResolveMainDatabaseConnectionString(iConxStr, False))
                Iconnx.Open()
                Using iCmd As New SQLiteCommand(istr, Iconnx)
                    Dim iReader As SQLiteDataReader = iCmd.ExecuteReader
                    Dim iNb As Integer = 1
                    Do While iReader.Read
                        iWord += Right("000" & iNb, 3) & ". " & iReader(0) & Environment.NewLine
                        iNb += 1
                    Loop
                End Using
            End Using
            If iWord.Length > 0 Then
                Dim iLength As Integer = iWord.Length - 2
                If iLength > 0 Then iWord = Left(iWord, iLength)
            End If
        Catch ex As Exception
            MsgBox("code Error 200:" & ex.Message)
            iWord = ""
        End Try
        If iWord <> "" Then
            ListePermissionCongeEnAttente += Environment.NewLine & iWord
        Else
            ListePermissionCongeEnAttente = ""
        End If
    End Function
    Public Function GetGeneralDatabaseConnectionString(Optional iConxStr As String = "") As String
        Dim source As String = iConxStr
        If String.IsNullOrWhiteSpace(source) Then
            If Not String.IsNullOrWhiteSpace(DbPathGeneral) Then
                source = "Data Source=" & DbPathGeneral & ";Version=3;"
            ElseIf Not String.IsNullOrWhiteSpace(DbPath) Then
                source = "Data Source=" & DbPath & ";Version=3;"
            Else
                source = "Data Source=C:\LkyRess\ManA.sqlite;Version=3;"
            End If
        End If

        Dim resolved As String = ResolveMainDatabaseConnectionString(source, True)
        If Not String.IsNullOrWhiteSpace(DbPathGeneral) Then
            Try
                Dim builder As New SQLiteConnectionStringBuilder(resolved)
                If IsMainDatabasePath(builder.DataSource) Then
                    builder.DataSource = DbPathGeneral
                    resolved = builder.ToString()
                End If
            Catch
                ' Conserver la chaîne résolue si elle ne peut pas être normalisée.
            End Try
        End If
        Return resolved
    End Function

    Public Sub EnsureJopeSchema(Optional connectionString As String = "")
        Dim resolvedConnectionString As String = GetGeneralDatabaseConnectionString(connectionString)
        Try
            Using connection As New SQLiteConnection(resolvedConnectionString)
                connection.Open()
                Using transaction As SQLiteTransaction = connection.BeginTransaction()
                    EnsureJopeSchema(connection, transaction)
                    transaction.Commit()
                End Using
            End Using
        Catch ex As Exception
            System.Diagnostics.Debug.WriteLine("Impossible de vérifier le schéma JOPE : " & ex.ToString())
        End Try
    End Sub

    Public Sub EnsureJopeSchema(connection As SQLiteConnection, transaction As SQLiteTransaction)
        ExecuteJopeSchemaNonQuery(
            "CREATE TABLE IF NOT EXISTS JOPE (" &
            "OrdrOperation INTEGER PRIMARY KEY AUTOINCREMENT, " &
            "DateOperation datetime NOT NULL DEFAULT (datetime('now','localtime')), " &
            "Operation varchar(255) NOT NULL, " &
            "Operateur varchar(255) NOT NULL, " &
            "ActionType varchar(50), " &
            "Entite varchar(100), " &
            "Cible varchar(255), " &
            "Details TEXT)", connection, transaction)

        EnsureJopeColumn(connection, transaction, "DateOperation", "datetime")
        EnsureJopeColumn(connection, transaction, "ActionType", "varchar(50)")
        EnsureJopeColumn(connection, transaction, "Entite", "varchar(100)")
        EnsureJopeColumn(connection, transaction, "Cible", "varchar(255)")
        EnsureJopeColumn(connection, transaction, "Details", "TEXT")

        ExecuteJopeSchemaNonQuery("CREATE INDEX IF NOT EXISTS idx_jope_date ON JOPE(DateOperation)", connection, transaction)
        ExecuteJopeSchemaNonQuery("CREATE INDEX IF NOT EXISTS idx_jope_operateur ON JOPE(Operateur)", connection, transaction)
        ExecuteJopeSchemaNonQuery("CREATE INDEX IF NOT EXISTS idx_jope_action ON JOPE(ActionType)", connection, transaction)
    End Sub

    Private Sub EnsureJopeColumn(connection As SQLiteConnection, transaction As SQLiteTransaction, columnName As String, columnType As String)
        Dim exists As Boolean = False
        Using cmd As New SQLiteCommand("PRAGMA table_info(JOPE)", connection, transaction)
            Using reader As SQLiteDataReader = cmd.ExecuteReader()
                While reader.Read()
                    If String.Equals(Convert.ToString(reader("name")), columnName, StringComparison.OrdinalIgnoreCase) Then
                        exists = True
                        Exit While
                    End If
                End While
            End Using
        End Using
        If Not exists Then
            ExecuteJopeSchemaNonQuery("ALTER TABLE JOPE ADD COLUMN " & columnName & " " & columnType, connection, transaction)
        End If
    End Sub

    Private Sub ExecuteJopeSchemaNonQuery(sql As String, connection As SQLiteConnection, transaction As SQLiteTransaction)
        Using cmd As New SQLiteCommand(sql, connection, transaction)
            cmd.ExecuteNonQuery()
        End Using
    End Sub

    Private Function NormalizeJopeOperator(Optional operateur As String = "") As String
        Dim value As String = If(String.IsNullOrWhiteSpace(operateur), UserName, operateur)
        If value Is Nothing Then value = ""
        value = value.Trim()
        If value.Length > 255 Then value = value.Substring(0, 255)
        Return value
    End Function

    Private Function NormalizeJopeText(value As String, Optional maxLength As Integer = 255) As String
        If value Is Nothing Then Return Nothing
        Dim normalized As String = value.Trim()
        If normalized = "" Then Return Nothing
        If maxLength > 0 AndAlso normalized.Length > maxLength Then
            normalized = normalized.Substring(0, maxLength)
        End If
        Return normalized
    End Function

    Public Sub JoperInTransaction(connection As SQLiteConnection,
                                  transaction As SQLiteTransaction,
                                  operation As String,
                                  Optional actionType As String = "",
                                  Optional entite As String = "",
                                  Optional cible As String = "",
                                  Optional details As String = "",
                                  Optional operateur As String = "")
        Dim normalizedActionType As String = If(actionType, "").Trim()
        If LocalModeBb AndAlso
           (String.Equals(normalizedActionType, "UPDATE", StringComparison.OrdinalIgnoreCase) OrElse
            String.Equals(normalizedActionType, "DELETE", StringComparison.OrdinalIgnoreCase)) Then
            Throw New InvalidOperationException(
                "Cette modification ou suppression a été annulée : les changements de données existantes ne sont pas repris lors de la fusion du mode local.")
        End If

        EnsureJopeSchema(connection, transaction)

        Dim opText As String = If(operation, "").Trim()
        If String.IsNullOrWhiteSpace(opText) Then opText = "Opération"
        If opText.Length > 255 Then opText = opText.Substring(0, 255)

        Dim finalActionType As String = NormalizeJopeText(actionType, 50)
        Dim finalEntite As String = NormalizeJopeText(entite, 100)
        Dim finalCible As String = NormalizeJopeText(cible, 255)
        Dim finalDetails As String = details
        If finalDetails IsNot Nothing Then
            finalDetails = finalDetails.Trim()
            If finalDetails = "" Then finalDetails = Nothing
        End If

        Using command As New SQLiteCommand(
            "INSERT INTO JOPE (DateOperation, Operation, Operateur, ActionType, Entite, Cible, Details) " &
            "VALUES (@dateOperation, @operation, @operateur, @actionType, @entite, @cible, @details)",
            connection, transaction)
            command.Parameters.AddWithValue("@dateOperation", Now.ToString("yyyy-MM-dd HH:mm:ss"))
            command.Parameters.AddWithValue("@operation", opText)
            command.Parameters.AddWithValue("@operateur", NormalizeJopeOperator(operateur))
            command.Parameters.AddWithValue("@actionType", If(finalActionType, CType(DBNull.Value, Object)))
            command.Parameters.AddWithValue("@entite", If(finalEntite, CType(DBNull.Value, Object)))
            command.Parameters.AddWithValue("@cible", If(finalCible, CType(DBNull.Value, Object)))
            command.Parameters.AddWithValue("@details", If(finalDetails, CType(DBNull.Value, Object)))
            command.ExecuteNonQuery()
        End Using
    End Sub

    Public Function Joper(ChaineDeMots As String,
                          Optional iConxStr As String = "Data Source=C:\LkyRess\ManA.sqlite;Version=3;",
                          Optional actionType As String = "",
                          Optional entite As String = "",
                          Optional cible As String = "",
                          Optional details As String = "") As Boolean
        Try
            Dim resolvedConnectionString As String = GetGeneralDatabaseConnectionString(iConxStr)
            Using connection As New SQLiteConnection(resolvedConnectionString)
                connection.Open()
                Using transaction As SQLiteTransaction = connection.BeginTransaction()
                    JoperInTransaction(connection, transaction, ChaineDeMots, actionType, entite, cible, details)
                    transaction.Commit()
                End Using
            End Using
            If Not LocalModeBb AndAlso IsMainDatabasePath(New SQLiteConnectionStringBuilder(resolvedConnectionString).DataSource) Then
                NotifyGeneralDatabaseChanged()
            End If
            Return True
        Catch ex As Exception
            System.Diagnostics.Debug.WriteLine("Échec de l'écriture dans le journal JOPE : " & ex.ToString())
            Return False
        End Try
    End Function
    Public Function SessLogin(Optional iConxStr As String = "Data Source=C:\LkyRess\ManA.sqlite;Version=3;") As Boolean
        SessLogin = False
        If Not LocalModeBb AndAlso Not maj() Then Return False
        'Dim iConxStr As String = $"Data Source={PaphBackUp()};Version=3;"
        Dim iUserName As String = UCase(UserName & "@" & My.Computer.Name)
        Dim writeConnectionString As String = ResolveMainDatabaseConnectionString(iConxStr, True)

        Try
            Using connection As New SQLiteConnection(writeConnectionString)
                connection.Open()
                Using transaction As SQLiteTransaction = connection.BeginTransaction()
                    Dim newSessionId As Integer
                    Using command As New SQLiteCommand(
                        "SELECT COALESCE(MAX(SesId), 0) + 1 FROM sesslog;", connection, transaction)
                        newSessionId = Convert.ToInt32(command.ExecuteScalar())
                    End Using

                    Using command As New SQLiteCommand(
                        "INSERT INTO SessLog (UserName, SesId) VALUES (@username, @sessionId);",
                        connection,
                        transaction)
                        command.Parameters.AddWithValue("@username", iUserName)
                        command.Parameters.AddWithValue("@sessionId", newSessionId)
                        command.ExecuteNonQuery()
                    End Using

                    transaction.Commit()
                    IdSession = newSessionId
                    SessLogin = True
                End Using
            End Using

            If SessLogin AndAlso Not LocalModeBb AndAlso
               IsMainDatabasePath(New SQLiteConnectionStringBuilder(writeConnectionString).DataSource) Then
                NotifyGeneralDatabaseChanged()
            End If
        Catch ex As SQLiteException
            System.Diagnostics.Debug.WriteLine("Échec de l'ouverture de session SQLite : " & ex.ToString())
            MsgBox(ex.Message)
        End Try
    End Function
    Public Function SessLogout(Optional iConxStr As String = "Data Source=C:\LkyRess\ManA.sqlite;Version=3;") As Boolean
        'Dim iConxStr As String = $"Data Source={PaphBackUp()};Version=3;"
        'Dim iUserName As String = UCase(UserName & "@" & My.Computer.Name)
        'IdSession = MayStatVal("select  max (SesId) from sesslog", iConxStr) + 1
        Dim iStr As String = "update SessLog  set DateFinSession=datetime() where SesId=" & IdSession & " "
        'ShowTempMsg(iStr)
        SessLogout = SaveNewData(iStr, iConxStr)
    End Function
    Public Function LoadUserProfil(LevelUser As Integer, Optional iConxStr As String = "Data Source=C:\LkyRess\ManA.sqlite;Version=3;") As Boolean
        LoadUserProfil = False
        If LevelUser = 1976 Then Exit Function
        Dim iStr As String = "select l.ProfilName,l.CanUserManage,l.CanGlobalDataManage,CanSocieteDataManage, "
        iStr &= " l.CanAddDattaOrdinary,l.CanModifyDattaOrdinary,l.CanDeleteDattaOrdinary,l.CanReadDattaOrdinary,"
        iStr &= " l.CanAddDattaSpecial,l.CanModifyDattaSpecial,l.CanDeleteDattaSpecial,l.CanReadDattaSpecial,"
        iStr &= " l.Description"
        iStr &= "  from ladawet l where l.Id=" & LevelUser
        iStr &= " "
        ' If File.Exists(Path.Combine(UserPath, "ManA.sqlite")) Then iConxStr = $"Data Source={Path.Combine(UserPath, "ManA.sqlite")};Version=3;"
        Try
            Using iConnex As New SQLiteConnection(iConxStr)
                iConnex.Open()
                Using iCmd As New SQLiteCommand(iStr, iConnex)
                    Dim iReader As SQLiteDataReader = iCmd.ExecuteReader
                    While iReader.Read
                        ProfilName = iReader(0)
                        CanUserManage = iReader(1)
                        CanGlobalDataManage = iReader(2)
                        CanSocieteDataManage = iReader(3)
                        CanAddDataOrdinary = iReader(4)
                        CanModifyDataOrdinary = iReader(5)
                        CanDeleteDataOrdinary = iReader(6)
                        CanReadDataOrdinary = iReader(7)
                        CanAddDataSpecial = iReader(8)
                        CanModifyDataSpecial = iReader(9)
                        CanDeleteDataSpecial = iReader(10)
                        CanReadDataSpecial = iReader(11)
                        DescriptionProfil = iReader(12)
                        LoadUserProfil = True
                    End While
                End Using
            End Using
        Catch ex As Exception
            System.Diagnostics.Debug.WriteLine("Impossible de charger le profil utilisateur : " & ex.ToString())
            LoadUserProfil = False
        End Try
    End Function

End Module
