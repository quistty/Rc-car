%% SPIRAL BEVEL GEAR DESIGN — edit only this section
% Save this file in the same folder as the SolidWorks parts.
% Close both SolidWorks parts before running. No Excel required.
clearvars;

z_p = 18;           % Pinion teeth
z_g = 76;           % Driven gear teeth
m = 1;              % Outer transverse module [mm]
b = 5;              % Face width along pitch cone [mm]
alpha = 20;         % Normal pressure angle [deg]
beta = 35;          % Spiral angle [deg]
backlash = 0.08;    % Total pair normal backlash [mm]
hand = 1;           % Pinion spiral hand: 1 or 2; mate opposite
hb = 1;             % Blank backing depth at mean cone [mm]

%% CALCULATIONS AND EXPORT — do not edit below
% Original model: 90 degree intersecting axes, zero hypoid offset.
% Spherical involute sections and logarithmic spiral, same as old workbook.
folder = fileparts(mfilename('fullpath'));
pinion = gearValues(z_p,z_g,m,b,alpha,beta,backlash,hand,hb);
driven = gearValues(z_g,z_p,m,b,alpha,beta,backlash,3-hand,hb);

% Write both equation files before replacing either destination.
writePair(folder,pinion,driven);

%% Local functions (no external files required)
function row = gearValues(N,Nm,m,b,alpha,beta,backlash,hand,hb)
    delta = atan(N/Nm);
    Re = m*sqrt(N^2+Nm^2)/2;
    Rm = Re-b/2;
    mn = m*Rm/Re*cosd(beta);
    alpha_t = atan(tand(alpha)/cosd(beta));
    BaseRad = asin(sin(delta)*cos(alpha_t));
    tip = delta+atan(mn/Rm);
    root = delta-atan(1.25*mn/Rm);
    back = root-atan(hb/Rm);
    clamp = @(x) min(1,max(-1,x));
    roll = @(theta) acos(clamp(cos(theta)/cos(BaseRad)))/sin(BaseRad);
    q0 = roll(max(BaseRad,root));
    q1 = roll(tip);
    Ip = roll(delta)-acos(clamp(tan(BaseRad)/tan(delta)));
    h = pi/(2*N)-backlash/(4*Re*sin(delta)*cosd(beta));
    FlankPhase = h+Ip;
    R = Re-b*(0:4)/4;
    k = tand(beta)/sin(delta);
    P = 2*pi+mod((3-2*hand)*k*log(R/Re),2*pi);
    row = [BaseRad,q0+1,q1-q0,FlankPhase,R,P,N,rad2deg([delta,tip,root,back])];
end

function writePair(folder,pinion,driven)
    names = {'PinionEquations.txt','DrivenEquations.txt'};
    stage = tempname(folder);
    mkdir(stage);
    cleanup = onCleanup(@() rmdir(stage,'s'));
    writeEquations(fullfile(stage,names{1}),pinion);
    writeEquations(fullfile(stage,names{2}),driven);
    for k = 1:2
        [ok,msg] = movefile(fullfile(stage,names{k}),fullfile(folder,names{k}),'f');
        if ~ok
            error('GearDesign:ExportFailed','Cannot replace %s: %s. Close SolidWorks and rerun both exports.',names{k},msg);
        end
    end
end

function writeEquations(target,values)
    dimensions = {'BaseRad','RollStartP1','RollSpan','FlankPhase', ...
        'R0','R1','R2','R3','R4','P0','P1','P2','P3','P4'};
    globals = {'ToothCount','PitchConeDeg','TipConeDeg','RootConeDeg','BackConeDeg'};
    fid = fopen(target,'wb');
    if fid < 0, error('Cannot write equation file: %s',target); end
    cleanup = onCleanup(@() fclose(fid));
    % Global variables are unitless; the original sketch uses mm carriers.
    for j = 1:5
        fprintf(fid,'"%s" = %.16f\r\n',globals{j},values(j+14));
    end
    for j = 1:14
        fprintf(fid,'"%s@GearParameters" = %.16fmm\r\n',dimensions{j},values(j));
    end
end
