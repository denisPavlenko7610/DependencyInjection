using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using UnityEditor;
using UnityEngine;

namespace RD.RepoTools
{
	/// <summary>
	/// Uploads Build/&lt;prefix&gt;-&lt;version&gt;.unitypackage into the package's current Asset Store draft with the
	/// Asset Store Tools API (reflection, its types are internal). Signs in with the Unity account of the Editor.
	/// Not part of the Asset Store package.
	/// </summary>
	internal static class StoreUploader
	{
		private const string ToolsAssembly = "asset-store-tools-editor";
		private const string PackageName = "RD Dependency Injection";

		[MenuItem("Tools/RD/Release/Upload Package To Store Draft")]
		private static void Upload() => _ = Run();

		private static async Task Run()
		{
			try
			{
				string root = Directory.GetParent(Application.dataPath).FullName;
				string product = File.ReadAllText(Path.Combine(root, "Tools", "product.json"));
				string version = Field(product, "version");
				string assetRoot = Field(product, "assetRoot");
				string file = Path.Combine(root, "Build", Field(product, "outputPrefix") + "-" + version + ".unitypackage");
				if (!File.Exists(file))
				{
					throw new FileNotFoundException("Build the package first.", file);
				}

				Assembly tools = AppDomain.CurrentDomain.GetAssemblies().First(a => a.GetName().Name == ToolsAssembly);
				object client = Activator.CreateInstance(tools.GetType("AssetStoreTools.Api.AssetStoreClient"));
				Type apiType = tools.GetType("AssetStoreTools.Api.AssetStoreApi");
				object api = Activator.CreateInstance(apiType, client);

				object auth = Activator.CreateInstance(tools.GetType("AssetStoreTools.Api.CloudTokenAuthentication"), CloudProjectSettings.accessToken);
				object login = await Call(apiType, api, "Authenticate", auth, default(System.Threading.CancellationToken));
				Check(login, "Sign-in");

				object packages = await Call(apiType, api, "GetPackages", default(System.Threading.CancellationToken));
				Check(packages, "Package list");
				object draft = null;
				foreach (object package in (IEnumerable)Get(packages, "Packages"))
				{
					Debug.Log($"[StoreUploader] {Get(package, "Name")}  status {Get(package, "Status")}  version id {Get(package, "VersionId")}");
					if ((string)Get(package, "Name") == PackageName && (string)Get(package, "Status") == "draft")
					{
						draft = package;
					}
				}
				if (draft == null)
				{
					throw new InvalidOperationException($"No draft of '{PackageName}'. Create a new draft in the Publisher Portal first.");
				}

				Type settingsType = tools.GetType("AssetStoreTools.Api.UnityPackageUploadSettings");
				object settings = Activator.CreateInstance(settingsType);
				settingsType.GetProperty("VersionId").SetValue(settings, Get(draft, "VersionId"));
				settingsType.GetProperty("UnityPackagePath").SetValue(settings, file);
				settingsType.GetProperty("RootGuid").SetValue(settings, AssetDatabase.AssetPathToGUID(assetRoot));
				settingsType.GetProperty("RootPath").SetValue(settings, assetRoot + "/");
				settingsType.GetProperty("ProjectPath").SetValue(settings, root.Replace('\\', '/'));
				object uploader = Activator.CreateInstance(tools.GetType("AssetStoreTools.Api.UnityPackageUploader"), settings);

				Debug.Log($"[StoreUploader] uploading {Path.GetFileName(file)} to draft {Get(draft, "VersionId")}...");
				object result = await Call(apiType, api, "UploadPackage", uploader, null, default(System.Threading.CancellationToken));
				Check(result, "Upload");
				Debug.Log($"[StoreUploader] uploaded {Path.GetFileName(file)} ({version}) to the '{PackageName}' draft.");
			}
			catch (Exception exception)
			{
				Debug.LogError("[StoreUploader] " + exception);
			}
		}

		private static async Task<object> Call(Type type, object target, string name, params object[] arguments)
		{
			MethodInfo method = type.GetMethods().First(m => m.Name == name && m.GetParameters().Length == arguments.Length);
			Task task = (Task)method.Invoke(target, arguments);
			await task;
			return task.GetType().GetProperty("Result").GetValue(task);
		}

		private static object Get(object target, string property) => target.GetType().GetProperty(property).GetValue(target);

		private static void Check(object response, string step)
		{
			if (!(bool)Get(response, "Success"))
			{
				throw new InvalidOperationException($"{step} failed: {Get(response, "Exception")}");
			}
		}

		private static string Field(string json, string name)
		{
			Match match = Regex.Match(json, "\"" + name + "\"\\s*:\\s*\"([^\"]+)\"");
			return match.Success ? match.Groups[1].Value : throw new InvalidOperationException("product.json has no " + name);
		}
	}
}
