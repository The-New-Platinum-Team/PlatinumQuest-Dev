//-----------------------------------------------------------------------------
// Portions Copyright (c) 2021 The Platinum Team
//
// Permission is hereby granted, free of charge, to any person obtaining a copy
// of this software and associated documentation files (the "Software"), to
// deal in the Software without restriction, including without limitation the
// rights to use, copy, modify, merge, publish, distribute, sublicense, and/or
// sell copies of the Software, and to permit persons to whom the Software is
// furnished to do so, subject to the following conditions:
//
// The above copyright notice and this permission notice shall be included in
// all copies or substantial portions of the Software.
//
// THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
// IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
// FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
// AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
// LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING
// FROM, OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER
// DEALINGS IN THE SOFTWARE.
//-----------------------------------------------------------------------------

//-----------------------------------------------------------------------------
// Torque Game Engine
//
// Portions Copyright (c) 2001 GarageGames.Com
// Portions Copyright (c) 2001 by Sierra Online, Inc.
//-----------------------------------------------------------------------------

//-----------------------------------------------------------------------------
// Server mission loading
//-----------------------------------------------------------------------------

// On every mission load except the first, there is a pause after
// the initial mission info is downloaded to the client.
$MissionLoadPause = 3000;

//-----------------------------------------------------------------------------

function loadMission(%missionName, %isFirstMission) {

	%isChallenge = strPos(%missionName, "challenge/data") != -1;
	if (%isChallenge) {
		%missionName = strReplace(%missionName, "challenge/data", "platinum/data");
		$Event::Modes = "challenge"; // This is such horrible, horrible hacks
	} else {
		$Event::Modes = "";
	}

	if ($loadingMission) {
		error("Already loading a mission! Please cancel the previous load first");
		return;
	}

	// Unload marbleland missions EXCEPT the one that is gonna be played
	%marblelandId = marblelandGetFileId(%missionName);
	if (%marblelandId !$= "") {
		if (marblelandHasMission(%marblelandId) && !marblelandMissionNeedsUpdate(%marblelandId)) {
			if (!marblelandLoad(%marblelandId)) {
				error("Could not load mission from marbleland: " @ %missionName);
				onMissionLoadFailed();
				return;
			}
			if (!isScriptFile(%missionName)) {
				error("Could not find mission " @ %missionName);
				onMissionLoadFailed();
				return;
			}
		} else {
			// Don't have this one yet... download it later in stage 1
		}
	} else {
		marblelandLoad(-1);

		if (!isScriptFile(%missionName)) {
			error("Could not find mission " @ %missionName);
			onMissionLoadFailed();
			return;
		}
	}

	%isChallenge = strPos(%missionName, "challenge/data") != -1;
	if (%isChallenge) {
		%missionName = strReplace(%missionName, "challenge/data", "platinum/data");
	}

	if ($loadingMission) {
		error("Already loading a mission! Please cancel the previous load first");
		return;
	}

	// Make sure all the clients have loaded the mission package too
	for (%i = 0; %i < ClientGroup.getCount(); %i ++) {
		%client = ClientGroup.getObject(%i);
		if (%client.getAddress() $= "local") {
			continue;
		}
		if (%marblelandId !$= "") {
			%client.marblelandLoad(%marblelandId);
		} else {
			%client.marblelandLoad(-1);
		}
	}

	for (%i = 0; %i < ClientGroup.getCount(); %i ++) {
		%client = ClientGroup.getObject(%i);
		%client.ready = false;
	}
	pruneFakeClients();

	$loadingMission = true;

	endMission();
	echo("*** LOADING MISSION: " @ %missionName);
	echo("*** Stage 1 load");

	// Reset all of these
	clearCenterPrintAll();
	clearBottomPrintAll();
	clearServerPaths();
	serverResetSyncObjects();

	// increment the mission sequence (used for ghost sequencing)
	$missionSequence++;
	$missionRunning = false;
	$Server::MissionFile = %missionName;
	$Server::Started = false;
	$Editor::Opened = false;

	// Download mission info to the clients
	%count = ClientGroup.getCount();
	for (%cl = 0; %cl < %count; %cl++) {
		%client = ClientGroup.getObject(%cl);
		sendLoadInfoToClient(%client);
		commandToClient(%client, 'ShowLoadScreen');
	}

	// Now that everyone knows they're loading, make sure we have the level from marbleland
	%marblelandId = marblelandGetFileId(%missionName);
	if (%marblelandId !$= "" && (!marblelandHasMission(%marblelandId) || marblelandMissionNeedsUpdate(%marblelandId))) {
		marblelandDownload(%marblelandId, LMS1_downloadFinished);
		return;
	}

	// Sanity
	if (!isScriptFile(%missionName)) {
		error("Could not find mission " @ %missionName);
		onMissionLoadFailed();
		return;
	}

	// if this isn't the first mission, allow some time for the server
	// to transmit information to the clients:
	if (%isFirstMission || $Server::ServerType $= "SinglePlayer")
		loadMissionStage2();
	else
		$LoadStage2 = schedule($MissionLoadPause, ServerGroup, loadMissionStage2);
}

function LMS1_downloadFinished(%id, %success) {
	echo("*** Stage 1 Marbleland Download " @ %id @ " finished: " @ %success);
	if (!%success) {
		error("Could not download marbleland mission " @ %id);
		onMissionLoadFailed();
		return;
	}
	if (!marblelandLoad(%id)) {
		error("Could not load mission from marbleland after download: " @ $Server::MissionFile);
		onMissionLoadFailed();
		return;
	}
	if (!isScriptFile($Server::MissionFile)) {
		error("Could not find mission after download: " @ $Server::MissionFile);
		onMissionLoadFailed();
		return;
	}

	// We don't need to delay, the download should have done that for us :)
	loadMissionStage2();
}

//-----------------------------------------------------------------------------

function loadMissionStage2() {
	$Server::_ServerType = $Server::ServerType;
	$Server::ServerType = "SinglePlayer";

	// Create the mission group off the ServerGroup
	echo("*** Stage 2 load");
	$instantGroup = ServerGroup;

	// Make sure the mission exists
	%file = $Server::MissionFile;

	//In case the level has the "Always trust this level" thing ticked.
	if ($pref::AlwaysTrust[$Server::MissionFile] == 1) {
		$trustlevel = 1;
	}

	// if (checkforMaliciousCode(%file) && !$trustlevel) {
	// 	MalcodeError("Level Loading Halted!", "The level you just tried to load might have Malicious Code, which could be used to alter game files. Please review the code detected and decide if you want to continue loading the level or not.");
	// 	return;
	// }

	//Level checking is over, change this back for future checks.
	$trustlevel = 0;

	if (!isScriptFile(%file)) {
		error("Could not find mission " @ %file);

		loadMissionFinish(false);
		return;
	}

	// Calculate the mission CRC.  The CRC is used by the clients
	// to caching mission lighting.
	$missionCRC = getFileCRC(%file);

	//Load modes as the correct server type
	$Server::ServerType = $Server::_ServerType;

	//Set the game mode before mission load, as some modes may have datablocks
	// that need to be created.

	%modes = resolveMissionGameModes($Server::MissionFile, "");
	setGameModes(%modes); //Custom game modes

	//Load mission as singleplayer
	$Server::ServerType = "SinglePlayer";

	//Reset function
	onBeforeMissionLoad();

	//Create this before we load
	new SimGroup(MissionCleanup);
	if (isObject(MissionCleanupObjs)) {
		// Delete all the stuff from it
		for (%i = 0; %i < MissionCleanupObjs.getSize(); %i++) {
			%entry = MissionCleanupObjs.getEntry(%i);
			if (isObject(%entry))
				%entry.delete();
		}
		MissionCleanupObjs.delete();
	}
	Array(MissionCleanupObjs);

	if (isObject(ShaderCleanupObjs)) {
		// Delete all the stuff from it
		for (%i = 0; %i < ShaderCleanupObjs.getSize(); %i++) {
			%entry = ShaderCleanupObjs.getEntry(%i);
			registerMaterial(%entry); // unregister the material entry
		}
		ShaderCleanupObjs.delete();
	}
	Array(ShaderCleanupObjs);

	// Pop the custom material stack
	while (getMaterialMapStackSize() > 0)
		popMaterialMap();

	// Push our current map for saving
	pushMaterialMap();

	// Load frictions and other "mis mod" stuff if we are not .mcs
	if (fileExt(%file) !$= ".mcs") {
		parseCustomAttributes(%file);
	}

	// Exec the mission, objects are added to the ServerGroup
	%oldError = $ScriptError;
	$ScriptError = "";
	exec(%file);
	%error = $ScriptError;
	$ScriptError = %oldError;

	if (!$Server::Dedicated && %error !$= "") {
		MessageBoxOk("Script Error", %error);
		loadMissionFinish(false);
		return;
	}

	//New compiled mcs missions need to have their LoadMission called
	if (fileExt(%file) $= ".mcs") {
		//MCS has a convenient function for loading
		%fn = "PQ_" @ alphaNum(fileBase(%file)) @ "_LoadMission";

		//Leaderboards need a separate method
		if (mp() || strPos(%file, "data/multiplayer") != -1) {
			%fn = "MP_" @ %fn;
		} else if (lb() || strPos(%file, "data/lb") != -1) {
			%fn = "LB_" @ %fn;
		}

		//Wtf
		if (!isFunction(%fn)) {
			error(".mcs file " @ %file @ " does not have the correct LoadMission function!");
			error("Should be " @ %fn @ " but no such function was found!");

			$ScriptError = $ScriptError NL ".mcs file " @ %file @ " does not have the correct LoadMission function! Should be " @ %fn @ " but no such function was found!";
			MessageBoxOk("Script Error", $ScriptError);
			loadMissionFinish(false);
			return;
		}

		//Load her up
		call(%fn);

		//Missions no longer have MissionInfo in the MissionGroup, so create one if needed
		if (!isObject(MissionInfo)) {
			//How nice
			%info = getMissionInfo($Server::MissionFile);
			//Copy it
			ServerGroup.add(new ScriptObject(MissionInfo));

			traceGuard();
			MissionInfo.setFields(%info.getFields());
			traceGuardEnd();
		} else {
			//Make sure this doesn't go in MissionGroup
			ServerGroup.add(MissionInfo);
		}
	}

	%script = filePath(%file) @ "/" @ fileBase(%file) @ ".cs";
	if (isScriptFile(%script)) {
		commandToAll('MissionScript', %script);
	}

	// If there was a problem with the load, let's try another mission
	if (!isObject(MissionGroup)) {
		error("No 'MissionGroup' found in mission \"" @ $missionName @ "\". Check your mission file for any syntax errors.");

		loadMissionFinish(false);
		return;
	}

	// Mission cleanup group
	$instantGroup = MissionCleanup;

	// Construct MOD paths
	pathOnMissionLoadDone();

	// Mission loading done...
	echo("*** Mission loaded");

	//Clear the camera and paths
	resetMovingObjects();
	ClientParentedObjects.clear();
	ClientMovingObjects.clear();

	//Update gravity and stuff
	applyGravity();

	if (!isObject(CameraPath1)) {
		generateDefaultCameraPath();
	}

	$Server::MissionName = MissionInfo.name;
	onServerInfoQuery();

	// Start all the clients in the mission
	$missionRunning = true;
	for (%clientIndex = 0; %clientIndex < ClientGroup.getCount(); %clientIndex++)
		ClientGroup.getObject(%clientIndex).loadMission();

	// Go ahead and launch the game
	onMissionLoaded();
	purgeResources();

	loadMissionFinish(true);
}

function loadMissionFinish(%success) {
	$loadingMission = false;

	if ($Server::_ServerType !$= "") {
		$Server::ServerType = $Server::_ServerType;
		$Server::_ServerType = "";
	}

	if (!%success) {
		onMissionLoadFailed();
	}
}

function parseCustomAttributes(%filePath) {
	%fo = new FileObject();
	%fo.openForRead(%filePath);

	// Parse // @physmaterial MaterialName friction:1.0 restitution:1.0 force:0.0 stuff

	while (!%fo.isEOF()) {
		%line = %fo.readLine();
		if (trim(%line) $= "//--- OBJECT WRITE BEGIN ---")
			break;
		if (getSubStr(%line, 0, 2) $= "//") {
			// Parse the friction regex!
			// Index of @physMaterial
			%startIdx = striStr(%line, "@physmaterial");
			if (%startIdx != -1) {
				%params = getSubStr(%line, %startIdx + 14, strlen(%line));
				%materialName = firstWord(%params);
				%materialProps = restWords(%params);
				// Iterate over the props
				%propCount = getWordCount(%materialProps);
				%materialProp = new MaterialProperty(%materialName @ "_Mat");
				for (%i = 0; %i < %propCount; %i++) {
					%paramString = strreplace(getWord(%materialProps, %i), ":", " ");
					%paramName = getWord(%paramString, 0);
					%paramValue = stripChars(getWord(%paramString, 1), "\"");
					%materialProp.setFieldValue(%paramName, %paramValue);
				}
				addMaterialMapping(%materialName, %materialName @ "_Mat");
			}

			// For particles
			%particleMatch = regexMatch(%line, "@particle\\s+(\\w+)");
			if (%particleMatch !$= "") {
				%matches = regexMatch(%line, "(\\w+):(\"[^\"]*\"|[^\\s;]+)");
				%emitterName = getWord(%particleMatch, 0);
				%ejectionPeriod = 100;
				%periodVariance = 0;
				%ejectionVelocity = 2;
				%velocityVariance = 1;
				%emitterLifetime = 0;
				%inheritedVelFactor = 0;
				%thetaMin = 0;
				%thetaMax = 90;
				%phiReferenceVel = 0;
				%phiVariance = 360;
				%ejectionOffset = 0;
				%textureName = "particles/smoke.png";
				%useInvAlpha = false;
				%spinSpeed = 0;
				%spinRandomMin = 0;
				%spinRandomMax = 0;
				%lifetime = 1000;
				%lifetimeVariance = 0;
				%constantAcceleration = 0;
				%gravityCoefficient = 0;
				%windCoefficient = 1.0;
				%dragCoefficient = 0;
				%colors[0] = "1 1 1 1";
				%colors[1] = "1 1 1 1";
				%colors[2] = "1 1 1 1";
				%colors[3] = "1 1 1 1";
				%sizes[0] = 1;
				%sizes[1] = 1;
				%sizes[2] = 1;
				%sizes[3] = 1;
				%times[0] = 0;
				%times[1] = 1;
				%times[2] = 2;
				%times[3] = 2;
				%attributeCount = getRecordCount(%matches);
				for (%i = 0; %i < %attributeCount; %i++) {
					%match = getRecord(%matches, %i);
					%paramName = getField(%match, 0);
					%paramValue = getField(%match, 1);

					// strip surrounding quotes
					if (getSubStr(%paramValue, 0, 1) $= "\"")
						%paramValue = getSubStr(%paramValue, 1, strLen(%paramValue) - 2);

					switch$ (%paramName) {
						case "ejectionperiod":
							%ejectionPeriod = %paramValue;
						case "periodvariance":
							%periodVariance = %paramValue;
						case "ejectionvelocity":
							%ejectionVelocity = %paramValue;
						case "velocityvariance":
							%velocityVariance = %paramValue;
						case "emitterlifetime":
							%emitterLifetime = %paramValue;
						case "inheritedvelfactor":
							%inheritedVelFactor = %paramValue;
						case "thetamin":
							%thetaMin = %paramValue;
						case "thetamax":
							%thetaMax = %paramValue;
						case "phireferencevel":
							%phiReferenceVel = %paramValue;
						case "phivariance":
							%phiVariance = %paramValue;
						case "ejectionoffset":
							%ejectionOffset = %paramValue;
						case "texture":
							%textureName = %paramValue;
						case "useinvalpha":
							%useInvAlpha = (%paramValue $= "1" || strlwr(%paramValue) $= "true");
						case "spinspeed":
							%spinSpeed = %paramValue;
						case "spinrandommin":
							%spinRandomMin = %paramValue;
						case "spinrandommax":
							%spinRandomMax = %paramValue;
						case "lifetime":
							%lifetime = %paramValue;
						case "lifetimevariance":
							%lifetimeVariance = %paramValue;
						case "dragcoefficient":
							%dragCoefficient = %paramValue;
						case "constantacceleration":
							%constantAcceleration = %paramValue;
						case "gravitycoefficient":
							%gravityCoefficient = %paramValue;
						case "windcoefficient":
							%windCoefficient = %paramValue;
						case "colors":
							%colorList = strreplace(%paramValue, ",", "\t");
							%colorCount = getFieldCount(%colorList);
							for (%c = 0; %c < %colorCount && %c < 4; %c++)
								%colors[%c] = getField(%colorList, %c);
						case "sizes":
							%sizeList = %paramValue;
							%sizeCount = getWordCount(%sizeList);
							for (%s = 0; %s < %sizeCount && %s < 4; %s++)
								%sizes[%s] = getWord(%sizeList, %s);
						case "times":
							%timeList = %paramValue;
							%timeCount = getWordCount(%timeList);
							for (%t = 0; %t < %timeCount && %t < 4; %t++)
								%times[%t] = getWord(%timeList, %t);
					}
				}

				// Now create the particle and the emitter
				datablock ParticleData(%emitterName @ "_Particle") {
					textureName = ($usermods @ "/data/" @ %textureName);
					animTexName[0] = ($usermods @ "/data/" @ %textureName);
					animateTexture = "0";
					framesPerSec = "1";
					dragCoefficient = %dragCoefficient;
					gravityCoefficient = %gravityCoefficient;
					inheritedVelFactor = %inheritedVelFactor;

					lifeTimeMS = %lifetime;
					lifetimeVarianceMS = %lifetimeVariance;

					spinSpeed = %spinSpeed;
					spinRandomMin = %spinRandomMin;
					spinRandomMax = %spinRandomMax;

					useInvAlpha = %useInvAlpha;

					colors[0] = %colors[0];
					colors[1] = %colors[1];
					colors[2] = %colors[2];
					colors[3] = %colors[3];

					sizes[0] = %sizes[0];
					sizes[1] = %sizes[1];
					sizes[2] = %sizes[2];
					sizes[3] = %sizes[3];

					times[0] = %times[0];
					times[1] = %times[1];
					times[2] = %times[2];
					times[3] = %times[3];
				};
				MissionCleanupObjs.addEntry(%emitterName @ "_Particle");
				datablock ParticleEmitterData(%emitterName) {
					className = "ParticleEmitterData";
					ejectionPeriodMS = %ejectionPeriod;
					periodVarianceMS = %periodVariance;
					ejectionVelocity = %ejectionVelocity;
					velocityVariance = %velocityVariance;
					thetaMin = %thetaMin;
					thetaMax = %thetaMax;
					phiReferenceVel = %phiReferenceVel;
					phiVariance = %phiVariance;
					lifetimeMS = %emitterLifetime;
					particles = (%emitterName @ "_Particle");
					ejectionOffset = %ejectionOffset;
				};
				MissionCleanupObjs.addEntry(%emitterName);
			}

			// For shaders
			%shaderMatch = regexMatch(%line, "@material\\s+(\\w+)");		
			if (%shaderMatch !$= "") {
				%matches = regexMatch(%line, "(\\w+):(\"[^\"]*\"|[^\\s;]+)");
				%materialName = getWord(%shaderMatch, 0);
				registerCustomShader(%materialName, %matches);
			}

			%shaderMatch = regexMatch(%line, "@pqmaterial\\s+(\\w+)");		
			if (%shaderMatch !$= "") {
				%matches = regexMatch(%line, "(\\w+):(\"[^\"]*\"|[^\\s;]+)");
				%materialName = getWord(%shaderMatch, 0);
				registerCustomShader(%materialName, %matches);
			}
		}
	}

	%fo.close();
	%fo.delete();
}

function fixMBUTexturePath(%path) {
	if (strpos(%path, "data/textures") == 0) {
		// This is an MBU path and we need to strip this off and return the correct one
		return strReplace(%path, "data/textures", "platinum/data/shaders/tex/mbu");
	}
	return "platinum/" @ %path;
}

function registerCustomShader(%materialName, %shaderDef) {
	%attributeCount = getRecordCount(%shaderDef);
	for (%i = 0; %i < %attributeCount; %i++) {
		%match = getRecord(%shaderDef, %i);
		%paramName = getField(%match, 0);
		%paramValue = getField(%match, 1);

		// strip surrounding quotes
		if (getSubStr(%paramValue, 0, 1) $= "\"")
			%paramValue = getSubStr(%paramValue, 1, strLen(%paramValue) - 2);

		%attribute[%paramName] = %paramValue;
	}

	%kind = %attribute["type"];
	%obj = -1;
	switch$(%kind) {
		case "DefaultMaterial":
			%isHalf = (%attribute["half"] $= "1" || strlwr(%attribute["half"]) $= "true");
			%obj = new ScriptObject() {
				diffuse = %attribute["diffuse"] !$= "" ? fixMBUTexturePath(%attribute["diffuse"]) : "platinum/data/shaders/DefaultDiffuse.png";
				normal = %attribute["normal"] !$= "" ? fixMBUTexturePath(%attribute["normal"]) : "platinum/data/shaders/DefaultNormal.png";
				reflectivity = %attribute["shininess"] !$= "" ? %attribute["shininess"] : "0";
				specularColor = %attribute["specular"] !$= "" ? %attribute["specular"] : "0 0 0 0";
				textureScale = %attribute["uvScale"] !$= "" ? (%attribute["uvScale"] SPC %attribute["uvScale"]) : "1 1";
				shader = %isHalf ? "MBUHalfTile" : "MBUMaterial";
			};
		case "DefaultCubemapMaterial":
			%obj = new ScriptObject() {
				diffuse = %attribute["diffuse"] !$= "" ? fixMBUTexturePath(%attribute["diffuse"]) : "platinum/data/shaders/DefaultDiffuse.png";
				normal = %attribute["normal"] !$= "" ? fixMBUTexturePath(%attribute["normal"]) : "platinum/data/shaders/DefaultNormal.png";
				reflectivity = %attribute["shininess"] !$= "" ? %attribute["shininess"] : "0";
				specularColor = %attribute["specular"] !$= "" ? %attribute["specular"] : "0 0 0 0";
				textureScale = %attribute["uvScale"] !$= "" ? (%attribute["uvScale"] SPC %attribute["uvScale"]) : "1 1";
				shader = "MBUSky";
			};
		case "DefaultNormalMaterial":
			%obj = new ScriptObject() {
				diffuse = %attribute["diffuse"] !$= "" ? fixMBUTexturePath(%attribute["diffuse"]) : "platinum/data/shaders/DefaultDiffuse.png";
				normal = "platinum/data/shaders/DefaultNormal.png";
				reflectivity = %attribute["shininess"] !$= "" ? %attribute["shininess"] : "0";
				specularColor = %attribute["specular"] !$= "" ? %attribute["specular"] : "0 0 0 0";
				textureScale = %attribute["uvScale"] !$= "" ? (%attribute["uvScale"] SPC %attribute["uvScale"]) : "1 1";
				shader = "MBUMaterial";
			};
		case "NoiseTileMaterial":
			%obj = new ScriptObject() {
				diffuse = %attribute["diffuse"] !$= "" ? fixMBUTexturePath(%attribute["diffuse"]) : "platinum/data/shaders/DefaultDiffuse.png";
				normal = %attribute["normal"] !$= "" ? fixMBUTexturePath(%attribute["normal"]) : "platinum/data/shaders/tex/mbu/tile_intermediate.normal.png";
				noise = %attribute["noise"] !$= "" ? fixMBUTexturePath(%attribute["noise"]) : "platinum/data/shaders/tex/mbu/noise.jpg";
				reflectivity = %attribute["shininess"] !$= "" ? %attribute["shininess"] : "0";
				specularColor = %attribute["specular"] !$= "" ? %attribute["specular"] : "0 0 0 0";
				textureScale = %attribute["uvScale"] !$= "" ? (%attribute["uvScale"] SPC %attribute["uvScale"]) : "1 1";
				shader = "MBUTile";
			};
		case "NormalMapMaterial":
			%obj = new ScriptObject() {
				diffuse = %attribute["diffuse"] !$= "" ? fixMBUTexturePath(%attribute["diffuse"]) : "platinum/data/shaders/DefaultDiffuse.png";
				normal = %attribute["normal"] !$= "" ? fixMBUTexturePath(%attribute["normal"]) : "platinum/data/shaders/DefaultNormal.png";
				reflectivity = 0;
				specularColor = "0 0 0 0";
				textureScale = "1 1";
				shader = "MBUMaterial";
			};
		case "PQMaterial":
			%isHalf = (%attribute["half"] $= "1" || strlwr(%attribute["half"]) $= "true");
			%obj = new ScriptObject() {
				diffuse = %attribute["diffuse"] !$= "" ? fixMBUTexturePath(%attribute["diffuse"]) : "platinum/data/shaders/DefaultDiffuse.png";
				normal = %attribute["normal"] !$= "" ? fixMBUTexturePath(%attribute["normal"]) : "platinum/data/shaders/DefaultNormal.png";
				specular = %attribute["specular"] !$= "" ? fixMBUTexturePath(%attribute["specular"]) : "platinum/data/shaders/DefaultSpec.png";
				textureScale = %attribute["secondaryFactor"] !$= "" ? (%attribute["secondaryFactor"] SPC %attribute["secondaryFactor"]) : "1 1";
				shader = "DefaultShader";
			};
		case "SkyboxIce":
			%isHalf = (%attribute["half"] $= "1" || strlwr(%attribute["half"]) $= "true");
			%obj = new ScriptObject() {
				diffuse = %attribute["diffuse"] !$= "" ? fixMBUTexturePath(%attribute["diffuse"]) : "platinum/data/shaders/DefaultDiffuse.png";
				normal = %attribute["normal"] !$= "" ? fixMBUTexturePath(%attribute["normal"]) : "platinum/data/shaders/DefaultNormal.png";
				specular = %attribute["specular"] !$= "" ? fixMBUTexturePath(%attribute["specular"]) : "platinum/data/shaders/DefaultSpec.png";
				reflectivity = %attribute["reflectivity"] !$= "" ? %attribute["reflectivity"] : "0.5";
				textureScale = %attribute["textureScale"] !$= "" ? %attribute["textureScale"] : "1 1";
				shader = "SkyboxIce";
			};
	}

	if (%obj != -1) {
		echo("Custom material" SPC %materialName SPC "registered!");
		registerMaterial(%materialName, %obj);
		ShaderCleanupObjs.addEntry(%materialName);
	}
}

function applyGravity() {
	if (MissionInfo.gravity $= "")
		$Game::Gravity = 20;
	else
		$Game::Gravity = MissionInfo.gravity;

	if (MissionInfo.jumpImpulse $= "")
		$Game::JumpImpulse = 7.5;
	else
		$Game::JumpImpulse = MissionInfo.jumpImpulse;

	if (MissionInfo.fanStrength $= "")
		$Game::FanStrength = 40;
	else
		$Game::FanStrength = MissionInfo.fanStrength;

	if (MissionInfo.marbleRadius $= "")
		$Game::MarbleRadius = 0.18975;
	else
		$Game::MarbleRadius = MissionInfo.marbleRadius;

//	echo("Found gravity:" SPC MissionInfo.gravity);
//	echo("Found jump:" SPC MissionInfo.jumpImpulse);
//	echo("Found fan strength:" SPC MissionInfo.fanStrength);

	for (%i = 0; %i < DataBlockGroup.getCount(); %i ++) {
		%db = DataBlockGroup.getObject(%i);
		if (%db.getClassName() $= "MarbleData" && !%db.nomods) {
			%db.gravity = $Game::Gravity;
			%db.jumpImpulse = $Game::JumpImpulse;
			%db.scale = $Game::MarbleRadius;
		}
		if (%db.getClassName() $= "StaticShapeData" && %db.className $= "Fan" && !%db.nomods) {
			%db.forceStrength[0] = $Game::FanStrength * %db.forceStrengthModifier[0];
		}
		if (%db.getClassName() $= "ParticleEmitterData" && (!%db.periodModified || %db.ejectionPeriodMS != %db.newPeriod || %db.periodVarianceMS != %db.newVarianceMS)) {
			if (%db.oldPeriod $= "")
				%db.oldPeriod = %db.ejectionPeriodMS;
			if (%db.oldVarianceMS $= "")
				%db.oldVarianceMS = %db.periodVarianceMS;

//			echo("Period was" SPC %db.oldPeriod);
			if ($pref::Video::ParticlesPercent == 0) {
				%db.ejectionPeriodMS = 1000000;
				%db.periodVarianceMS = 500000;
			} else {
				%db.ejectionPeriodMS = max(mCeil(%db.oldPeriod * (1 / $pref::Video::ParticlesPercent)), 1);
				%db.periodVarianceMS = max(mCeil(%db.oldVarianceMS * (1 / $pref::Video::ParticlesPercent)), 1);
			}
			%db.newPeriod = %db.ejectionPeriodMS;
			%db.newVarianceMS = %db.periodVarianceMS;
//			echo("Period is" SPC %db.newPeriod);
			%db.periodModified = true;
		}
	}
}

//-----------------------------------------------------------------------------

function onMissionLoadFailed() {
	$instantGroup = RootGroup;
	$MissionRunning = false;

	//Load failed!
	if ($Menu::Startup) {
		$Menu::Startup = false;

		//Ah dicks
		error("Error in loading startup mission! Need to get to the main menu somehow!");
		$pref::AnimatePreviews = 0;
		$ScriptError = addRecord($ScriptError, "Due to script errors, level previews have been disabled.");
		%file = $Server::MissionFile;

		menuDestroyServer();
		menuSetMission(%file);
	} else {
		endMission();
	}

	commandToAll('MissionLoadFailed');
}

//-----------------------------------------------------------------------------

function endMission(%noSend) {
	$Server::Loaded = false;
	$Editor::Enabled = false;

	if (!isObject(MissionGroup))
		return;

	endFireWorks();

	echo("*** ENDING MISSION");

	// Inform the game code we're done.
	onMissionEnded();

	// Inform the clients
	for (%clientIndex = 0; %clientIndex < ClientGroup.getCount(); %clientIndex++) {
		// clear ghosts and paths from all clients
		%cl = ClientGroup.getObject(%clientIndex);
		if (!%noSend)
			%cl.endMission();
		%cl.resetGhosting();
		%cl.clearPaths();
	}

	// Delete everything
	while (isObject(MissionGroup))
		MissionGroup.delete();
	while (isObject(MissionCleanup))
		MissionCleanup.delete();
	while (isObject(FXGroup))
		FXGroup.delete();

	$ServerGroup.delete();
	$ServerGroup = new SimGroup(ServerGroup);

	//Clean up the last mission
	flushInteriorRenderBuffers();
	cleanupReflectiveMarble();
	loadMissionFinish(true);
}

//-----------------------------------------------------------------------------

function MPsendImageFile() {
	//Major hacks in this function: send the image file via an AudioProfile.
	// Security warning: technically this will allow any host to send any file.
	// Probably never going to be a problem though.

	// Create the mission image sender
	if (isObject(MissionImageSender))
		MissionImageSender.delete();

	// Try to find their image
	$MP::MissionImage = filePath($Server::MissionFile) @ "/" @ fileBase($Server::MissionFile) @ ".png";
	if (!isFile($MP::MissionImage))
		$MP::MissionImage = filePath($Server::MissionFile) @ "/" @ fileBase($Server::MissionFile) @ ".jpg";
	if (!isFile($MP::MissionImage))
		$MP::MissionImage = filePath($Server::MissionFile) @ "/" @ fileBase($Server::MissionFile) @ ".bmp";

	// If we found it, create an AudioProfile for us
	if (isFile($MP::MissionImage)) {
		//We can use a global variable to make this eval much simpler
		eval("datablock AudioProfile(MissionImageSender) {" @
		     "filename = $MP::MissionImage;" @
		     "description = \"AudioDefault3d\";" @
		     "};");
	}
}

/**
 * @param {GameConnection} %this
 */
function GameConnection::sendMissionScript(%this) {
	for (%i = 0; %i < %client.sentFiles; %i ++) {
		%client.sentFile[%client.sentFile[%i]] = "";
		%client.sentFile[%i] = "";
	}
	%client.sentFiles = 0;

	if (fileExt($Server::MissionFile) $= ".mcs") {
		//Don't send people mcs files cause they break stuff
		return;
	} else {
		%script = filePath($Server::MissionFile) @ "/" @ fileBase($Server::MissionFile) @ ".cs";
		if (isFile(%script)) {
			commandToClient(%this, 'MissionScript', %script, false, "");
		} else if (isFile(%script @ ".dso")) {
			commandToClient(%this, 'MissionScript', %script @ ".dso", true, "");
		} else {
			commandToClient(%this, 'MissionScript', "", false, -1);
		}
	}
}

/**
 * @param {GameConnection} %client
 */
function serverCmdMissionScriptError(%client, %file, %dso) {
	if (%dso) {
		error("Client" SPC %client.getUsername() SPC "does not have compiled script" SPC %file @ ". You need to send it to them.");
	} else if (!%client.sentFile[%file]) {
		error("Client" SPC %client.getUsername() SPC "does not have script" SPC %file @ ". Sending it automagically.");
		%client.sendFile(%file);
		%client.sentFile[%file] = true;
		%client.sentFile[%client.sentFiles] = %file;
		%client.sentFiles ++;
		commandToClient(%client, 'MissionScript', %file, false, "");
	}
}
