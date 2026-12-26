# smart-career-readiness-system
Final Year Project - Smart Career Exploration and Readiness Web System for University Students

## Career Explorer data setup

The web app reads occupational interests from SQL Server. Only the catalogue importer and source-dependent tests need the local O*NET files. The approved manifest, source metadata, validation reports and checksums are repository inputs. The raw archive and extracted tables are local inputs.

1. Use .NET 10 and EF Core tools 10.0. Configure the development DefaultConnection for the approved local SmartCareerDB. The import guard requires the original development server DESKTOP-N7746K8 and no pending migrations. A different machine requires an approved change to the guard.
2. Put the [O*NET 31.0 JSON archive](https://www.onetcenter.org/dl_files/database/db_31_0_json.zip) in `data/onet-31.0/db_31_0_json.zip`. Verify its SHA-256 against `smartcareer-175-career-approved-checksums.sha256` before extracting. Place the JSON files directly in `data/onet-31.0/raw/db_31_0_json/`, including `career_interest_types.json` and `level_scale_anchors.json` for tests. Keep the original bytes. The old unapproved selection CSV is unnecessary. The approved manifest and career validation report retain their exact CRLF bytes via Git -text attributes because the importer checks their SHA-256 hashes. Use --dataset-root data/related-fields for the related-fields importer.
3. Run from the repository root. Check that the dry run reports PASS, 175 careers and 1,050 CareerInterests before updating the verified development database.

```powershell
dotnet run --project SmartCareer.CatalogImport -- --dry-run
dotnet ef database update --project SmartCareer.Web
dotnet run --project SmartCareer.CatalogImport -- --import --confirm-database SmartCareerDB --confirm-server DESKTOP-N7746K8 --confirm-dataset "O*NET 31.0"
dotnet test SmartCareer.Web.Tests
```

The importer checks the approved manifest, archive hashes and extracted files. It inserts into an empty catalogue or adds missing data to an exact catalogue. Partial or conflicting interest data stops the import. A repeat should return AlreadyCurrent.

The six OI elements 1.B.1.a through 1.B.1.f represent Realistic, Investigative, Artistic, Social, Enterprising and Conventional in order. The filter includes each occupation where the selected area's rating equals the highest of its six ratings. It includes ties and uses no student scores. SmartCareer selected and reformatted a subset of the [O*NET 31.0 Database](https://www.onetcenter.org/license_db.html) by the U.S. Department of Labor, Employment and Training Administration under [CC BY 4.0](https://creativecommons.org/licenses/by/4.0/). O*NET® is a USDOL/ETA trademark. USDOL/ETA has not endorsed these changes.
